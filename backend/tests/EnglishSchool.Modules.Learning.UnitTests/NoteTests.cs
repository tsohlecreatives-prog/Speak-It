using EnglishSchool.Modules.Learning.Domain;
using EnglishSchool.SharedKernel;

namespace EnglishSchool.Modules.Learning.UnitTests;

public sealed class NoteTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Writing_trims_the_ends_and_keeps_the_text()
    {
        var note = Note.Write(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
            "  hello = sawubona\r\n<b>not bold</b>  ", 42, Now);

        note.Body.ShouldBe("hello = sawubona\n<b>not bold</b>"); // kept as typed; the page shows it escaped
        note.PositionSeconds.ShouldBe(42);
        note.CreatedAt.ShouldBe(Now);
        note.UpdatedAt.ShouldBe(Now);
    }

    [Fact]
    public void Editing_changes_the_text_and_the_updated_time_only()
    {
        var note = Note.Write(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "first", null, Now);

        note.Edit(" second ", Now.AddHours(1));

        note.Body.ShouldBe("second");
        note.CreatedAt.ShouldBe(Now);
        note.UpdatedAt.ShouldBe(Now.AddHours(1));
    }

    [Fact]
    public void The_body_is_tagged_as_personal_data() =>
        typeof(Note).GetProperty(nameof(Note.Body))!.GetCustomAttributes(typeof(PersonalDataAttribute), true).ShouldNotBeEmpty();
}
