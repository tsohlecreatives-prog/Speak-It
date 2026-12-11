using EnglishSchool.Modules.Enrolment.Contracts;
using EnglishSchool.Modules.Identity.Contracts;
using EnglishSchool.Modules.Learning.Domain;
using EnglishSchool.Modules.Learning.Infrastructure;
using EnglishSchool.SharedKernel.Endpoints;
using EnglishSchool.SharedKernel.Persistence;
using EnglishSchool.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EnglishSchool.Modules.Learning.Features;

internal static class LearningErrors
{
    public static readonly Error ItemNotFound = Error.NotFound("learning.item_not_found", "We couldn't find that lesson.");

    public static readonly Error ItemLocked = Error.Forbidden("learning.item_locked", "This lesson isn't open yet.");
}

/// <summary>
/// Records progress. Who may: the learner themselves, or their account holder (a parent working through a lesson
/// with a young child on the parent's device). Anyone else gets "not found", so enrolments can't be probed.
/// Enrolment decides whether the item is open (D4); a locked item can't be completed.
/// </summary>
internal sealed class ProgressHandler(
    LearningModuleDbContext db,
    IEnrolmentModule enrolment,
    IIdentityModule identity,
    ICurrentAccount caller,
    TimeProvider timeProvider)
{
    /// <summary>Marks an item done. Repeats change nothing (idempotent); completion never goes backwards.</summary>
    public async Task<Result> CompleteAsync(Guid enrolmentId, Guid itemId, CancellationToken ct)
    {
        if (caller.AccountId is not { } accountId || caller.UserId is not { } userId)
        {
            return LearningErrors.ItemNotFound;
        }

        var access = await enrolment.GetItemAccessAsync(enrolmentId, itemId, ct);
        if (access is null || access.AccountId != accountId || !await MayRecordAsync(access, accountId, userId, ct))
        {
            return LearningErrors.ItemNotFound;
        }

        if (!access.CanOpen)
        {
            return LearningErrors.ItemLocked;
        }

        var now = timeProvider.GetUtcNow();
        var progress = await db.Progress.SingleOrDefaultAsync(p => p.LearnerId == access.LearnerId && p.LessonItemId == itemId, ct);
        if (progress is null)
        {
            progress = ItemProgress.Start(accountId, access.LearnerId, enrolmentId, itemId, now);
            db.Progress.Add(progress);
        }

        if (!progress.Complete(enrolmentId, now))
        {
            return Result.Success();
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // The same request twice at once: the other one recorded it.
        }

        return Result.Success();
    }

    private async Task<bool> MayRecordAsync(ItemAccessInfo access, Guid accountId, Guid userId, CancellationToken ct) =>
        access.LearnerUserId == userId || (await identity.GetAccountMembersAsync(accountId, ct))?.HolderUserId == userId;
}

internal static class ProgressEndpoints
{
    /// <summary><c>POST /api/v1/learning/enrolments/{enrolmentId}/items/{itemId}/complete</c>: 204; 403 locked; 404.</summary>
    public static void MapProgressEndpoints(this IEndpointRouteBuilder learning) =>
        learning.MapPost("/enrolments/{enrolmentId:guid}/items/{itemId:guid}/complete", async (
                Guid enrolmentId, Guid itemId, ProgressHandler handler, CancellationToken ct) =>
                (await handler.CompleteAsync(enrolmentId, itemId, ct)).Match(TypedResults.NoContent))
            .WithName("CompleteLessonItem")
            .WithSummary("Mark a lesson item as done (repeats change nothing)")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
}
