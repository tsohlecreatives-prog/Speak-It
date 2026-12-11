using EnglishSchool.Modules.Learning.Contracts;
using EnglishSchool.SharedKernel.Domain;

namespace EnglishSchool.Modules.Learning.Domain;

public enum ProgressStatus
{
    InProgress,
    Completed,
}

/// <summary>
/// One learner's progress on one lesson item (unique per learner and item, so it survives a new enrolment on the
/// same course version). Completion never goes backwards (Stage 3 plan D6).
/// </summary>
public sealed class ItemProgress : AggregateRoot
{
    private ItemProgress()
    {
    }

    public Guid AccountId { get; private set; }

    public Guid LearnerId { get; private set; }

    /// <summary>The enrolment it was recorded under (the latest one, if the learner re-enrols).</summary>
    public Guid EnrolmentId { get; private set; }

    public Guid LessonItemId { get; private set; }

    public ProgressStatus Status { get; private set; }

    /// <summary>Where to resume a video, in seconds (used once the player arrives, Stage 3 step 4).</summary>
    public int? LastPositionSeconds { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static ItemProgress Start(Guid accountId, Guid learnerId, Guid enrolmentId, Guid lessonItemId, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        AccountId = accountId,
        LearnerId = learnerId,
        EnrolmentId = enrolmentId,
        LessonItemId = lessonItemId,
        Status = ProgressStatus.InProgress,
        UpdatedAt = now,
    };

    /// <summary>Marks the item completed. Returns false (and changes nothing) if it already was.</summary>
    public bool Complete(Guid enrolmentId, DateTimeOffset now)
    {
        if (Status == ProgressStatus.Completed)
        {
            return false;
        }

        Status = ProgressStatus.Completed;
        EnrolmentId = enrolmentId;
        CompletedAt = now;
        UpdatedAt = now;
        Raise(new ItemCompleted(Guid.CreateVersion7(), now, AccountId, LearnerId, enrolmentId, LessonItemId));
        return true;
    }
}
