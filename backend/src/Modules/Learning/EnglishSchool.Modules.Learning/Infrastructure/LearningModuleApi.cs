using EnglishSchool.Modules.Learning.Contracts;
using EnglishSchool.Modules.Learning.Domain;
using Microsoft.EntityFrameworkCore;

namespace EnglishSchool.Modules.Learning.Infrastructure;

/// <summary>Learning's public contract. The caller has checked the learner, so the account filter is lifted.</summary>
internal sealed class LearningModuleApi(LearningModuleDbContext db) : ILearningModule
{
    public async Task<IReadOnlySet<Guid>> GetCompletedItemsAsync(
        Guid learnerId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        if (itemIds.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var ids = itemIds.ToList();
        var completed = await db.Progress.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.LearnerId == learnerId && p.Status == ProgressStatus.Completed && ids.Contains(p.LessonItemId))
            .Select(p => p.LessonItemId)
            .ToListAsync(cancellationToken);
        return completed.ToHashSet();
    }
}
