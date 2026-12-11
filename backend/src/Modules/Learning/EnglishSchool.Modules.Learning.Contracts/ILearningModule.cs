namespace EnglishSchool.Modules.Learning.Contracts;

/// <summary>What other modules may ask Learning. Enrolment uses it to evaluate "after the previous item" (D4).</summary>
public interface ILearningModule
{
    /// <summary>
    /// Which of <paramref name="itemIds"/> the learner has completed. The caller has already checked the learner
    /// belongs to it, so this is not limited to the signed-in account.
    /// </summary>
    Task<IReadOnlySet<Guid>> GetCompletedItemsAsync(Guid learnerId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);
}
