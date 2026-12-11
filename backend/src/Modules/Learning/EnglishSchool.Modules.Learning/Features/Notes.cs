using EnglishSchool.Modules.Enrolment.Contracts;
using EnglishSchool.Modules.Identity.Contracts;
using EnglishSchool.Modules.Learning.Domain;
using EnglishSchool.Modules.Learning.Infrastructure;
using EnglishSchool.SharedKernel.Endpoints;
using EnglishSchool.SharedKernel.Persistence;
using EnglishSchool.SharedKernel.Results;
using EnglishSchool.SharedKernel.Validation;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace EnglishSchool.Modules.Learning.Features;

/// <summary>Write a note on a lesson.</summary>
/// <param name="Body">Plain text, up to 2,000 characters.</param>
/// <param name="PositionSeconds">Optional moment in the lesson video.</param>
public sealed record WriteNoteRequest(string Body, int? PositionSeconds);

/// <summary>Change a note's text.</summary>
public sealed record EditNoteRequest(string Body);

/// <summary>A note as the learner (or their guardian) sees it. <see cref="CanEdit"/> is true only for the learner.</summary>
public sealed record NoteDto(Guid Id, string Body, int? PositionSeconds, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool CanEdit);

internal sealed class WriteNoteValidator : AbstractValidator<WriteNoteRequest>
{
    public WriteNoteValidator()
    {
        RuleFor(r => r.Body).Must(b => !string.IsNullOrWhiteSpace(b)).WithErrorCode("learning.note_required")
            .MaximumLength(Note.MaxLength).WithErrorCode("learning.note_too_long");
        RuleFor(r => r.PositionSeconds).GreaterThanOrEqualTo(0);
    }
}

internal sealed class EditNoteValidator : AbstractValidator<EditNoteRequest>
{
    public EditNoteValidator() =>
        RuleFor(r => r.Body).Must(b => !string.IsNullOrWhiteSpace(b)).WithErrorCode("learning.note_required")
            .MaximumLength(Note.MaxLength).WithErrorCode("learning.note_too_long");
}

/// <summary>
/// Notes (D9): private to the learner, who alone writes, edits and deletes them; the account holder (guardian) can
/// read them, in line with the safeguarding rule that nothing about a child is hidden from their guardian. Tutors
/// never see notes. Anyone else gets "not found".
/// </summary>
internal sealed class NotesHandler(
    LearningModuleDbContext db,
    IEnrolmentModule enrolment,
    IIdentityModule identity,
    ICurrentAccount caller,
    TimeProvider timeProvider)
{
    internal static readonly Error ReadOnly =
        Error.Forbidden("learning.notes_read_only", "Only the learner can write or change their notes.");

    internal static readonly Error NoteNotFound = Error.NotFound("learning.note_not_found", "We couldn't find that note.");

    public async Task<Result<IReadOnlyList<NoteDto>>> ListAsync(Guid enrolmentId, Guid itemId, CancellationToken ct)
    {
        if (await WhoAsync(enrolmentId, itemId, ct) is not { } who)
        {
            return LearningErrors.ItemNotFound;
        }

        var notes = await db.Notes.AsNoTracking()
            .Where(n => n.LearnerId == who.Access.LearnerId && n.LessonItemId == itemId)
            .OrderBy(n => n.CreatedAt)
            .ToListAsync(ct);
        return notes.Select(n => Dto(n, who.IsLearner)).ToList();
    }

    public async Task<Result<NoteDto>> WriteAsync(Guid enrolmentId, Guid itemId, WriteNoteRequest request, CancellationToken ct)
    {
        if (await WhoAsync(enrolmentId, itemId, ct) is not { } who)
        {
            return LearningErrors.ItemNotFound;
        }

        if (!who.IsLearner)
        {
            return ReadOnly;
        }

        if (!who.Access.CanOpen)
        {
            return LearningErrors.ItemLocked;
        }

        var note = Note.Write(who.Access.AccountId, who.Access.LearnerId, enrolmentId, itemId, request.Body,
            request.PositionSeconds, timeProvider.GetUtcNow());
        db.Notes.Add(note);
        await db.SaveChangesAsync(ct);
        return Dto(note, canEdit: true);
    }

    public async Task<Result<NoteDto>> EditAsync(Guid enrolmentId, Guid itemId, Guid noteId, EditNoteRequest request, CancellationToken ct)
    {
        var found = await OwnNoteAsync(enrolmentId, itemId, noteId, ct);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        found.Value.Edit(request.Body, timeProvider.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return Dto(found.Value, canEdit: true);
    }

    public async Task<Result> DeleteAsync(Guid enrolmentId, Guid itemId, Guid noteId, CancellationToken ct)
    {
        var found = await OwnNoteAsync(enrolmentId, itemId, noteId, ct);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        db.Notes.Remove(found.Value);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    private async Task<Result<Note>> OwnNoteAsync(Guid enrolmentId, Guid itemId, Guid noteId, CancellationToken ct)
    {
        if (await WhoAsync(enrolmentId, itemId, ct) is not { } who)
        {
            return LearningErrors.ItemNotFound;
        }

        if (!who.IsLearner)
        {
            return ReadOnly;
        }

        var note = await db.Notes.SingleOrDefaultAsync(
            n => n.Id == noteId && n.LearnerId == who.Access.LearnerId && n.LessonItemId == itemId, ct);
        return note is null ? NoteNotFound : note;
    }

    /// <summary>The item's access and whether the caller is the learner (true) or their account holder (false).</summary>
    private async Task<(ItemAccessInfo Access, bool IsLearner)?> WhoAsync(Guid enrolmentId, Guid itemId, CancellationToken ct)
    {
        if (caller.AccountId is not { } accountId || caller.UserId is not { } userId)
        {
            return null;
        }

        var access = await enrolment.GetItemAccessAsync(enrolmentId, itemId, ct);
        if (access is null || access.AccountId != accountId)
        {
            return null;
        }

        if (access.LearnerUserId == userId)
        {
            return (access, true);
        }

        return (await identity.GetAccountMembersAsync(accountId, ct))?.HolderUserId == userId ? (access, false) : null;
    }

    private static NoteDto Dto(Note n, bool canEdit) => new(n.Id, n.Body, n.PositionSeconds, n.CreatedAt, n.UpdatedAt, canEdit);
}

internal static class NotesEndpoints
{
    public static void MapNotesEndpoints(this IEndpointRouteBuilder learning)
    {
        var notes = learning.MapGroup("/enrolments/{enrolmentId:guid}/items/{itemId:guid}/notes");

        notes.MapGet("/", async (Guid enrolmentId, Guid itemId, NotesHandler handler, CancellationToken ct) =>
                (await handler.ListAsync(enrolmentId, itemId, ct)).Match(list => TypedResults.Ok(list)))
            .WithName("ListNotes")
            .WithSummary("The learner's notes on a lesson (their guardian can read them)")
            .Produces<IReadOnlyList<NoteDto>>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        notes.MapPost("/", async (Guid enrolmentId, Guid itemId, WriteNoteRequest request, NotesHandler handler, CancellationToken ct) =>
                (await handler.WriteAsync(enrolmentId, itemId, request, ct)).Match(note => TypedResults.Created(
                    $"/api/v1/learning/enrolments/{enrolmentId}/items/{itemId}/notes/{note.Id}", note)))
            .WithValidation<WriteNoteRequest>()
            .WithName("WriteNote")
            .WithSummary("Write a note on a lesson (the learner only)")
            .Produces<NoteDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        notes.MapPut("/{noteId:guid}", async (
                Guid enrolmentId, Guid itemId, Guid noteId, EditNoteRequest request, NotesHandler handler, CancellationToken ct) =>
                (await handler.EditAsync(enrolmentId, itemId, noteId, request, ct)).Match(note => TypedResults.Ok(note)))
            .WithValidation<EditNoteRequest>()
            .WithName("EditNote")
            .WithSummary("Change a note (the learner only)")
            .Produces<NoteDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        notes.MapDelete("/{noteId:guid}", async (Guid enrolmentId, Guid itemId, Guid noteId, NotesHandler handler, CancellationToken ct) =>
                (await handler.DeleteAsync(enrolmentId, itemId, noteId, ct)).Match(TypedResults.NoContent))
            .WithName("DeleteNote")
            .WithSummary("Delete a note (the learner only)")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
