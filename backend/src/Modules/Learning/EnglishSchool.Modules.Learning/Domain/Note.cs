using EnglishSchool.SharedKernel;
using EnglishSchool.SharedKernel.Domain;

namespace EnglishSchool.Modules.Learning.Domain;

/// <summary>
/// A learner's private note on a lesson item (Stage 3 plan D9). Only the learner writes, edits or deletes it; their
/// account holder (a guardian) can read it; tutors never see it. Plain text, shown escaped.
/// </summary>
public sealed class Note : Entity
{
    public const int MaxLength = 2000;

    private Note()
    {
    }

    public Guid AccountId { get; private set; }

    public Guid LearnerId { get; private set; }

    public Guid EnrolmentId { get; private set; }

    public Guid LessonItemId { get; private set; }

    [PersonalData]
    public string Body { get; private set; } = string.Empty;

    /// <summary>A moment in the lesson video, in seconds (used once the player arrives).</summary>
    public int? PositionSeconds { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Note Write(
        Guid accountId, Guid learnerId, Guid enrolmentId, Guid lessonItemId, string body, int? positionSeconds, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        AccountId = accountId,
        LearnerId = learnerId,
        EnrolmentId = enrolmentId,
        LessonItemId = lessonItemId,
        Body = Clean(body),
        PositionSeconds = positionSeconds,
        CreatedAt = now,
        UpdatedAt = now,
    };

    public void Edit(string body, DateTimeOffset now)
    {
        Body = Clean(body);
        UpdatedAt = now;
    }

    /// <summary>Trims the ends and normalises line breaks; the text is otherwise kept exactly as typed.</summary>
    internal static string Clean(string body) => body.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
}
