using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EnglishSchool.IntegrationTests.Infrastructure;
using EnglishSchool.Modules.Learning.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EnglishSchool.IntegrationTests.Learning;

/// <summary>
/// Lesson progress (Stage 3 step 3a): completing a lesson is saved on the server, unlocks "after the previous item"
/// lessons straight away, never goes backwards, can't be done on a locked lesson, and only the learner and their
/// account holder can record it.
/// </summary>
public sealed class ProgressTests(ApiFactory factory) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ResetDatabaseAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Completing_a_lesson_is_saved_and_unlocks_the_next_one()
    {
        var (child, enrolmentId, items) = await ChildWithCourseAsync(withAfterPreviousItem: true);
        items[1].GetProperty("access").GetString().ShouldBe("Locked");
        items[1].GetProperty("lockReason").GetString().ShouldBe("PreviousNotCompleted");
        items[0].GetProperty("completed").GetBoolean().ShouldBeFalse();

        (await child.PostAsync(Complete(enrolmentId, items[0]), new { })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var after = await OutlineItemsAsync(child, enrolmentId);
        after[0].GetProperty("completed").GetBoolean().ShouldBeTrue();
        after[1].GetProperty("access").GetString().ShouldBe("Open");
        (await child.Http.GetAsync(Item(enrolmentId, after[1]), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var list = await child.Http.GetFromJsonAsync<JsonElement>("/api/v1/enrolments", Ct);
        var enrolment = list.EnumerateArray().ShouldHaveSingleItem();
        enrolment.GetProperty("lessonsDone").GetInt32().ShouldBe(1);
        enrolment.GetProperty("lessonCount").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Completing_twice_changes_nothing()
    {
        var (child, enrolmentId, items) = await ChildWithCourseAsync();

        (await child.PostAsync(Complete(enrolmentId, items[0]), new { })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var first = await CompletedAtAsync();
        (await child.PostAsync(Complete(enrolmentId, items[0]), new { })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await CompletedAtAsync()).ShouldBe(first);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LearningModuleDbContext>();
        (await db.Progress.IgnoreQueryFilters().CountAsync(Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task A_locked_lesson_cannot_be_completed()
    {
        var (child, enrolmentId, items) = await ChildWithCourseAsync(withAfterPreviousItem: true);

        var response = await child.PostAsync(Complete(enrolmentId, items[1]), new { });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ApiClient.ProblemAsync(response)).GetProperty("code").GetString().ShouldBe("learning.item_locked");
        (await OutlineItemsAsync(child, enrolmentId))[1].GetProperty("completed").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task The_account_holder_can_record_progress_for_their_child()
    {
        var (_, enrolmentId, items, guardian) = await ChildWithCourseAndGuardianAsync();

        (await guardian.PostAsync(Complete(enrolmentId, items[0]), new { })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await OutlineItemsAsync(guardian, enrolmentId))[0].GetProperty("completed").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Other_accounts_siblings_and_unknown_lessons_get_not_found()
    {
        var (_, enrolmentId, items, guardian) = await ChildWithCourseAndGuardianAsync();
        var me = await guardian.Http.GetFromJsonAsync<JsonElement>("/api/v1/me", Ct);
        var guardianEmail = me.GetProperty("user").GetProperty("email").GetString()!;
        var sibling = await TestUsers.ChildOfAsync(factory, guardianEmail, pin: "730195");
        var siblingClient = new ApiClient(factory.CreateClient());
        (await siblingClient.PostAsync("/api/v1/auth/sign-in/child", new { username = sibling, pin = "730195" }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        siblingClient.ForgetAntiforgeryToken();
        var stranger = new ApiClient(factory.CreateClient());
        var strangerEmail = await TestUsers.ConfirmedGuardianAsync(factory, stranger);
        await stranger.PostAsync("/api/v1/auth/sign-in", new { email = strangerEmail, password = TestUsers.Password, rememberMe = false });
        stranger.ForgetAntiforgeryToken();

        foreach (var client in new[] { stranger, siblingClient })
        {
            var response = await client.PostAsync(Complete(enrolmentId, items[0]), new { });
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        (await guardian.PostAsync($"/api/v1/learning/enrolments/{enrolmentId}/items/{Guid.CreateVersion7()}/complete", new { }))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await guardian.PostAsync($"/api/v1/learning/enrolments/{Guid.CreateVersion7()}/items/{items[0].GetProperty("id").GetGuid()}/complete", new { }))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await OutlineItemsAsync(guardian, enrolmentId))[0].GetProperty("completed").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Signed_out_visitors_cannot_record_progress()
    {
        var anonymous = factory.CreateClient();

        var response = await anonymous.PostAsync(
            $"/api/v1/learning/enrolments/{Guid.CreateVersion7()}/items/{Guid.CreateVersion7()}/complete", null, Ct);

        response.StatusCode.ShouldBeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.BadRequest); // no session, no antiforgery token
    }

    private async Task<DateTimeOffset?> CompletedAtAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LearningModuleDbContext>();
        return (await db.Progress.IgnoreQueryFilters().SingleAsync(Ct)).CompletedAt;
    }

    private static string Complete(Guid enrolmentId, JsonElement item) =>
        $"/api/v1/learning/enrolments/{enrolmentId}/items/{item.GetProperty("id").GetGuid()}/complete";

    private static string Item(Guid enrolmentId, JsonElement item) =>
        $"/api/v1/enrolments/{enrolmentId}/items/{item.GetProperty("id").GetGuid()}";

    private static async Task<List<JsonElement>> OutlineItemsAsync(ApiClient client, Guid enrolmentId)
    {
        var outline = await client.Http.GetFromJsonAsync<JsonElement>($"/api/v1/enrolments/{enrolmentId}/outline", Ct);
        return outline.GetProperty("modules")[0].GetProperty("items").EnumerateArray().ToList();
    }

    private async Task<(ApiClient Child, Guid EnrolmentId, List<JsonElement> Items)> ChildWithCourseAsync(bool withAfterPreviousItem = false)
    {
        var (child, enrolmentId, items, _) = await ChildWithCourseAndGuardianAsync(withAfterPreviousItem);
        return (child, enrolmentId, items);
    }

    private async Task<(ApiClient Child, Guid EnrolmentId, List<JsonElement> Items, ApiClient Guardian)> ChildWithCourseAndGuardianAsync(
        bool withAfterPreviousItem = false)
    {
        var (admin, _, _) = await TestStaff.SignedInAdminAsync(factory);
        var (courseId, _) = await TestCatalogue.PublishedCourseAsync(admin, "Progress English", withAfterPreviousItem: withAfterPreviousItem);

        var guardian = new ApiClient(factory.CreateClient());
        var email = await TestUsers.ConfirmedGuardianAsync(factory, guardian);
        (await guardian.PostAsync("/api/v1/auth/sign-in", new { email, password = TestUsers.Password, rememberMe = false }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        guardian.ForgetAntiforgeryToken();
        var username = await TestUsers.ChildOfAsync(factory, email);
        var me = await guardian.Http.GetFromJsonAsync<JsonElement>("/api/v1/me", Ct);
        var learnerId = me.GetProperty("learners").EnumerateArray()
            .Single(l => l.GetProperty("username").GetString() == username).GetProperty("id").GetGuid();
        var trial = await guardian.PostAsync("/api/v1/enrolments/trials", new { learnerId, courseId });
        trial.StatusCode.ShouldBe(HttpStatusCode.Created, await trial.Content.ReadAsStringAsync(Ct));
        var enrolmentId = (await trial.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();

        var child = new ApiClient(factory.CreateClient());
        (await child.PostAsync("/api/v1/auth/sign-in/child", new { username, pin = "482915" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        child.ForgetAntiforgeryToken();
        return (child, enrolmentId, await OutlineItemsAsync(child, enrolmentId), guardian);
    }
}
