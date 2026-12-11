using EnglishSchool.SharedKernel.Events;

namespace EnglishSchool.Modules.Learning.Contracts;

// Integration events published by Learning. They carry IDs and facts only: no names or emails.

/// <summary>A learner completed a lesson item for the first time (never raised twice for the same item).</summary>
public sealed record ItemCompleted(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid AccountId,
    Guid LearnerId,
    Guid EnrolmentId,
    Guid LessonItemId) : IIntegrationEvent;
