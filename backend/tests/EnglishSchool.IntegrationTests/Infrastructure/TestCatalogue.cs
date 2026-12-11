using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace EnglishSchool.IntegrationTests.Infrastructure;

/// <summary>Builds courses through the admin API, for tests in other modules that need one.</summary>
public static class TestCatalogue
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Creates a course with one open reading (and, if asked, a second reading that opens after 7 days, and/or a
    /// reading that opens after the previous item is completed), submits and publishes it.
    /// </summary>
    public static async Task<(Guid CourseId, Guid VersionId)> PublishedCourseAsync(
        ApiClient admin, string title = "Everyday English", bool withLockedItem = false, bool withAfterPreviousItem = false)
    {
        var (courseId, draft) = await DraftCourseAsync(admin, title);
        var v = await GetAsync(admin, draft);
        v = await OkAsync(admin, HttpMethod.Post, $"{Version(draft)}/modules", new { title = "Week 1", week = 1 }, v);
        var moduleId = v.GetProperty("modules")[0].GetProperty("id").GetGuid();
        v = await OkAsync(admin, HttpMethod.Post, $"{Version(draft)}/modules/{moduleId}/items", new
        {
            type = "Reading", title = "Hello", isGraded = false, isFreePreview = false, estimatedMinutes = 10,
            dueOffsetDays = (int?)null, unlockRule = new { kind = "Always", days = (int?)null }, mediaId = (Guid?)null,
            bodyMarkdown = "Some text",
        }, v);
        if (withLockedItem)
        {
            v = await OkAsync(admin, HttpMethod.Post, $"{Version(draft)}/modules/{moduleId}/items", new
            {
                type = "Reading", title = "Later", isGraded = false, isFreePreview = false, estimatedMinutes = 5,
                dueOffsetDays = (int?)10, unlockRule = new { kind = "AfterDays", days = (int?)7 }, mediaId = (Guid?)null,
                bodyMarkdown = "Later text",
            }, v);
        }

        if (withAfterPreviousItem)
        {
            v = await OkAsync(admin, HttpMethod.Post, $"{Version(draft)}/modules/{moduleId}/items", new
            {
                type = "Reading", title = "Next", isGraded = false, isFreePreview = false, estimatedMinutes = 5,
                dueOffsetDays = (int?)null, unlockRule = new { kind = "AfterPrevious", days = (int?)null }, mediaId = (Guid?)null,
                bodyMarkdown = "Next text",
            }, v);
        }

        v = await OkAsync(admin, HttpMethod.Post, $"{Version(draft)}/submit", null, v);
        await OkAsync(admin, HttpMethod.Post, $"{Version(draft)}/publish", null, v);
        return (courseId, draft);
    }

    /// <summary>Creates a course whose only version is still a draft.</summary>
    public static async Task<(Guid CourseId, Guid DraftVersionId)> DraftCourseAsync(ApiClient admin, string title = "Everyday English")
    {
        var tracks = await admin.Http.GetFromJsonAsync<JsonElement>("/api/v1/catalogue/tracks", Ct);
        var trackId = tracks.EnumerateArray().First().GetProperty("id").GetGuid();
        var response = await admin.PostAsync("/api/v1/catalogue/courses",
            new { trackId, level = "A1", slug = $"course-{Guid.NewGuid():N}", title, summary = "For beginners" });
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return (body.GetProperty("course").GetProperty("id").GetGuid(), body.GetProperty("draftVersionId").GetGuid());
    }

    private static string Version(Guid id) => $"/api/v1/catalogue/versions/{id}";

    private static Task<JsonElement> GetAsync(ApiClient admin, Guid id) =>
        admin.Http.GetFromJsonAsync<JsonElement>(Version(id), Ct);

    private static async Task<JsonElement> OkAsync(ApiClient client, HttpMethod method, string path, object? body, JsonElement current)
    {
        var response = await client.SendAsync(method, path, body, current.GetProperty("rowVersion").GetUInt32());
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }
}
