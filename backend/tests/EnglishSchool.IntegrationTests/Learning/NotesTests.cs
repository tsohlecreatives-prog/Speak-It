using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EnglishSchool.IntegrationTests.Infrastructure;

namespace EnglishSchool.IntegrationTests.Learning;

/// <summary>
/// Notes (Stage 3 plan D9): the learner writes, edits and deletes their own notes; their guardian can read them but
/// not change them; siblings and other accounts can't see them; locked lessons can't be noted.
/// </summary>
public sealed class NotesTests(ApiFactory factory) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ResetDatabaseAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_learner_writes_edits_and_deletes_a_note()
    {
        var (child, _, enrolmentId, items) = await SetUpAsync();
        var url = Notes(enrolmentId, items[0]);

        var created = await child.PostAsync(url, new { body = "  hello = sawubona ", positionSeconds = (int?)null });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var note = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
        note.GetProperty("body").GetString().ShouldBe("hello = sawubona");
        note.GetProperty("canEdit").GetBoolean().ShouldBeTrue();
        var noteId = note.GetProperty("id").GetGuid();

        (await child.SendAsync(HttpMethod.Put, $"{url}/{noteId}", new { body = "hello = sawubona (Zulu)" }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        var list = await child.Http.GetFromJsonAsync<JsonElement>(url, Ct);
        list.EnumerateArray().ShouldHaveSingleItem().GetProperty("body").GetString().ShouldBe("hello = sawubona (Zulu)");

        (await child.SendAsync(HttpMethod.Delete, $"{url}/{noteId}", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await child.Http.GetFromJsonAsync<JsonElement>(url, Ct)).GetArrayLength().ShouldBe(0);
        (await child.SendAsync(HttpMethod.Delete, $"{url}/{noteId}", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_guardian_can_read_but_not_change_a_childs_notes()
    {
        var (child, guardian, enrolmentId, items) = await SetUpAsync();
        var url = Notes(enrolmentId, items[0]);
        var created = await child.PostAsync(url, new { body = "my secret word", positionSeconds = (int?)null });
        var noteId = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();

        var seen = (await guardian.Http.GetFromJsonAsync<JsonElement>(url, Ct)).EnumerateArray().ShouldHaveSingleItem();
        seen.GetProperty("body").GetString().ShouldBe("my secret word");
        seen.GetProperty("canEdit").GetBoolean().ShouldBeFalse();

        await ProblemAsync(await guardian.PostAsync(url, new { body = "written by parent", positionSeconds = (int?)null }),
            HttpStatusCode.Forbidden, "learning.notes_read_only");
        await ProblemAsync(await guardian.SendAsync(HttpMethod.Put, $"{url}/{noteId}", new { body = "changed" }),
            HttpStatusCode.Forbidden, "learning.notes_read_only");
        await ProblemAsync(await guardian.SendAsync(HttpMethod.Delete, $"{url}/{noteId}", null),
            HttpStatusCode.Forbidden, "learning.notes_read_only");
        (await child.Http.GetFromJsonAsync<JsonElement>(url, Ct)).GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Siblings_and_other_accounts_cannot_see_or_change_notes()
    {
        var (child, guardian, enrolmentId, items) = await SetUpAsync();
        var url = Notes(enrolmentId, items[0]);
        var created = await child.PostAsync(url, new { body = "private", positionSeconds = (int?)null });
        var noteId = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();

        var guardianEmail = (await guardian.Http.GetFromJsonAsync<JsonElement>("/api/v1/me", Ct)).GetProperty("user").GetProperty("email").GetString()!;
        var sibling = await TestUsers.ChildOfAsync(factory, guardianEmail, pin: "730195");
        var siblingClient = new ApiClient(factory.CreateClient());
        (await siblingClient.PostAsync("/api/v1/auth/sign-in/child", new { username = sibling, pin = "730195" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        siblingClient.ForgetAntiforgeryToken();
        var stranger = new ApiClient(factory.CreateClient());
        var strangerEmail = await TestUsers.ConfirmedGuardianAsync(factory, stranger);
        await stranger.PostAsync("/api/v1/auth/sign-in", new { email = strangerEmail, password = TestUsers.Password, rememberMe = false });
        stranger.ForgetAntiforgeryToken();

        foreach (var other in new[] { siblingClient, stranger })
        {
            (await other.Http.GetAsync(url, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await other.PostAsync(url, new { body = "x", positionSeconds = (int?)null })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await other.SendAsync(HttpMethod.Put, $"{url}/{noteId}", new { body = "x" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await other.SendAsync(HttpMethod.Delete, $"{url}/{noteId}", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        (await child.Http.GetFromJsonAsync<JsonElement>(url, Ct)).EnumerateArray().ShouldHaveSingleItem()
            .GetProperty("body").GetString().ShouldBe("private");
    }

    [Fact]
    public async Task Empty_too_long_and_locked_lesson_notes_are_refused()
    {
        var (child, _, enrolmentId, items) = await SetUpAsync(withAfterPreviousItem: true);
        var url = Notes(enrolmentId, items[0]);

        await ProblemAsync(await child.PostAsync(url, new { body = "   ", positionSeconds = (int?)null }), HttpStatusCode.BadRequest, null);
        await ProblemAsync(await child.PostAsync(url, new { body = new string('a', 2001), positionSeconds = (int?)null }), HttpStatusCode.BadRequest, null);
        (await child.PostAsync(url, new { body = new string('a', 2000), positionSeconds = (int?)null })).StatusCode.ShouldBe(HttpStatusCode.Created);

        await ProblemAsync(await child.PostAsync(Notes(enrolmentId, items[1]), new { body = "too early", positionSeconds = (int?)null }),
            HttpStatusCode.Forbidden, "learning.item_locked");
    }

    private static async Task ProblemAsync(HttpResponseMessage response, HttpStatusCode status, string? code)
    {
        response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync(Ct));
        if (code is not null)
        {
            (await ApiClient.ProblemAsync(response)).GetProperty("code").GetString().ShouldBe(code);
        }
    }

    private static string Notes(Guid enrolmentId, JsonElement item) =>
        $"/api/v1/learning/enrolments/{enrolmentId}/items/{item.GetProperty("id").GetGuid()}/notes";

    private async Task<(ApiClient Child, ApiClient Guardian, Guid EnrolmentId, List<JsonElement> Items)> SetUpAsync(bool withAfterPreviousItem = false)
    {
        var (admin, _, _) = await TestStaff.SignedInAdminAsync(factory);
        var (courseId, _) = await TestCatalogue.PublishedCourseAsync(admin, "Notes English", withAfterPreviousItem: withAfterPreviousItem);

        var guardian = new ApiClient(factory.CreateClient());
        var email = await TestUsers.ConfirmedGuardianAsync(factory, guardian);
        (await guardian.PostAsync("/api/v1/auth/sign-in", new { email, password = TestUsers.Password, rememberMe = false })).StatusCode.ShouldBe(HttpStatusCode.OK);
        guardian.ForgetAntiforgeryToken();
        var username = await TestUsers.ChildOfAsync(factory, email);
        var me = await guardian.Http.GetFromJsonAsync<JsonElement>("/api/v1/me", Ct);
        var learnerId = me.GetProperty("learners").EnumerateArray()
            .Single(l => l.GetProperty("username").GetString() == username).GetProperty("id").GetGuid();
        var trial = await guardian.PostAsync("/api/v1/enrolments/trials", new { learnerId, courseId });
        trial.StatusCode.ShouldBe(HttpStatusCode.Created);
        var enrolmentId = (await trial.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();

        var child = new ApiClient(factory.CreateClient());
        (await child.PostAsync("/api/v1/auth/sign-in/child", new { username, pin = "482915" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        child.ForgetAntiforgeryToken();
        var outline = await child.Http.GetFromJsonAsync<JsonElement>($"/api/v1/enrolments/{enrolmentId}/outline", Ct);
        return (child, guardian, enrolmentId, outline.GetProperty("modules")[0].GetProperty("items").EnumerateArray().ToList());
    }
}
