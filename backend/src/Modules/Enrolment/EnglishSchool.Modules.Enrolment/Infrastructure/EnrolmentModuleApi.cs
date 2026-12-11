using EnglishSchool.Modules.Catalogue.Contracts;
using EnglishSchool.Modules.Enrolment.Contracts;
using EnglishSchool.Modules.Enrolment.Features;
using EnglishSchool.Modules.Learning.Contracts;
using Microsoft.EntityFrameworkCore;

namespace EnglishSchool.Modules.Enrolment.Infrastructure;

/// <summary>
/// Enrolment's public contract. Callers pass a learner they have already checked belongs to the caller, so the
/// account filter is lifted and the lookup is by learner ID only.
/// </summary>
internal sealed class EnrolmentModuleApi(
    EnrolmentModuleDbContext db, ICatalogueModule catalogue, ILearningModule learning, TimeProvider timeProvider) : IEnrolmentModule
{
    public async Task<EnrolmentInfo?> GetEnrolmentAsync(Guid learnerId, Guid courseVersionId, CancellationToken cancellationToken)
    {
        var enrolment = await db.Enrolments.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.LearnerId == learnerId && e.CourseVersionId == courseVersionId)
            .OrderByDescending(e => e.EnrolledAt)
            .FirstOrDefaultAsync(cancellationToken);
        return enrolment is null ? null : ToInfo(enrolment, timeProvider.GetUtcNow());
    }

    public async Task<IReadOnlyList<EnrolmentInfo>> GetEnrolmentsAsync(Guid learnerId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var enrolments = await db.Enrolments.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.LearnerId == learnerId)
            .OrderByDescending(e => e.EnrolledAt)
            .ToListAsync(cancellationToken);
        return enrolments.Select(e => ToInfo(e, now)).ToList();
    }

    public async Task<ItemAccessInfo?> GetItemAccessAsync(Guid enrolmentId, Guid itemId, CancellationToken cancellationToken)
    {
        var enrolment = await db.Enrolments.IgnoreQueryFilters().AsNoTracking()
            .SingleOrDefaultAsync(e => e.Id == enrolmentId, cancellationToken);
        if (enrolment is null)
        {
            return null;
        }

        var outline = await catalogue.GetPublishedOutlineAsync(enrolment.CourseVersionId, cancellationToken);
        var items = outline?.Modules.SelectMany(m => m.Items).Select(i => i.Id).ToList();
        if (outline is null || items is null || !items.Contains(itemId))
        {
            return null;
        }

        var completed = await learning.GetCompletedItemsAsync(enrolment.LearnerId, items, cancellationToken);
        var state = EnrolmentHandler.Evaluate(enrolment, outline, completed, timeProvider.GetUtcNow()).Single(s => s.ItemId == itemId);
        return new ItemAccessInfo(enrolment.Id, enrolment.AccountId, enrolment.LearnerId, enrolment.LearnerUserId, itemId, state.CanOpen);
    }

    internal static EnrolmentInfo ToInfo(Domain.Enrolment e, DateTimeOffset now) => new(
        e.Id, e.AccountId, e.LearnerId, e.CourseId, e.CourseVersionId, e.Status.ToString(), e.EnrolledAt, e.AccessUntil,
        e.HasAccess(now));
}
