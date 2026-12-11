using EnglishSchool.Modules.Learning.Contracts;
using EnglishSchool.Modules.Learning.Domain;

namespace EnglishSchool.Modules.Learning.UnitTests;

public sealed class ItemProgressTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Account = Guid.CreateVersion7();
    private static readonly Guid Learner = Guid.CreateVersion7();
    private static readonly Guid Enrolment = Guid.CreateVersion7();
    private static readonly Guid Item = Guid.CreateVersion7();

    [Fact]
    public void A_new_record_is_in_progress()
    {
        var progress = ItemProgress.Start(Account, Learner, Enrolment, Item, Now);

        progress.Status.ShouldBe(ProgressStatus.InProgress);
        progress.CompletedAt.ShouldBeNull();
        progress.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Completing_records_the_time_and_raises_one_event()
    {
        var progress = ItemProgress.Start(Account, Learner, Enrolment, Item, Now);

        progress.Complete(Enrolment, Now.AddMinutes(5)).ShouldBeTrue();

        progress.Status.ShouldBe(ProgressStatus.Completed);
        progress.CompletedAt.ShouldBe(Now.AddMinutes(5));
        var completed = progress.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<ItemCompleted>();
        completed.LearnerId.ShouldBe(Learner);
        completed.LessonItemId.ShouldBe(Item);
        completed.EnrolmentId.ShouldBe(Enrolment);
        completed.AccountId.ShouldBe(Account);
    }

    [Fact]
    public void Completing_again_changes_nothing_and_raises_nothing()
    {
        var progress = ItemProgress.Start(Account, Learner, Enrolment, Item, Now);
        progress.Complete(Enrolment, Now.AddMinutes(5));
        progress.ClearDomainEvents();

        progress.Complete(Guid.CreateVersion7(), Now.AddDays(1)).ShouldBeFalse();

        progress.CompletedAt.ShouldBe(Now.AddMinutes(5)); // never moves
        progress.EnrolmentId.ShouldBe(Enrolment);
        progress.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Completing_under_a_newer_enrolment_records_that_enrolment()
    {
        var progress = ItemProgress.Start(Account, Learner, Enrolment, Item, Now);
        var newer = Guid.CreateVersion7();

        progress.Complete(newer, Now);

        progress.EnrolmentId.ShouldBe(newer);
    }
}
