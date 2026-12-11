namespace EnglishSchool.Modules.Enrolment.Contracts;

/// <summary>
/// What other modules may ask Enrolment. Enrolment is the only place that answers "may this learner open this
/// item?" (CLAUDE.md). Learning asks it before recording progress.
/// </summary>
public interface IEnrolmentModule
{
    /// <summary>The learner's enrolment on a course version, whatever its status, or null if there is none.</summary>
    Task<EnrolmentInfo?> GetEnrolmentAsync(Guid learnerId, Guid courseVersionId, CancellationToken cancellationToken);

    /// <summary>All of a learner's enrolments, newest first.</summary>
    Task<IReadOnlyList<EnrolmentInfo>> GetEnrolmentsAsync(Guid learnerId, CancellationToken cancellationToken);

    /// <summary>
    /// Whether the enrolment's learner may open the item right now, or null if the enrolment or the item (in its
    /// pinned version) doesn't exist. Not limited to the signed-in account: the caller checks ownership.
    /// </summary>
    Task<ItemAccessInfo?> GetItemAccessAsync(Guid enrolmentId, Guid itemId, CancellationToken cancellationToken);
}

/// <summary>The answer to "may this learner open this item?" with the enrolment's owners, for the caller's checks.</summary>
public sealed record ItemAccessInfo(Guid EnrolmentId, Guid AccountId, Guid LearnerId, Guid LearnerUserId, Guid ItemId, bool CanOpen);

/// <summary>
/// <see cref="Status"/> is "Trial" or "Ended" in Stage 3 (paid states arrive with Billing in Stage 4).
/// <see cref="HasAccess"/> is worked out at the time of the call.
/// </summary>
public sealed record EnrolmentInfo(
    Guid Id,
    Guid AccountId,
    Guid LearnerId,
    Guid CourseId,
    Guid CourseVersionId,
    string Status,
    DateTimeOffset EnrolledAt,
    DateTimeOffset? AccessUntil,
    bool HasAccess);
