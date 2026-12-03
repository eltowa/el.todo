using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Scheduling;

/// <summary>Covers the not-found and validation branches of reminders and recurrence.</summary>
[Collection("Postgres")]
[Trait("Category", "Scheduling")]
public sealed class SchedulingErrorTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Reminder_error_paths()
    {
        await RegisterLoginAsync("sched-err-rem@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Rem WS", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);
        Guid todoId = await CreateTodoAsync(token, workspaceId, "Remind me");

        Guid missing = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync($"/api/v1/todos/{missing}/reminders")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync($"/api/v1/todos/{missing}/reminders", token, new { kind = "BeforeDue", offsetMinutes = 30 })).StatusCode);

        // Validation: past absolute reminder and out-of-range offset.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "Absolute", remindAt = "2020-01-01T00:00:00Z" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "BeforeDue", offsetMinutes = 0 })).StatusCode);

        using HttpResponseMessage reminder = await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "BeforeDue", offsetMinutes = 30 });
        Assert.Equal(HttpStatusCode.Created, reminder.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await PatchJsonAsync($"/api/v1/todos/{todoId}/reminders/{missing}", token, new { offsetMinutes = 15 })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/todos/{todoId}/reminders/{missing}", token)).StatusCode);
    }
    [Fact]
    public async Task Recurrence_error_paths()
    {
        await RegisterLoginAsync("sched-err-rec@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Rec WS", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);
        Guid todoId = await CreateTodoAsync(token, workspaceId, "Repeat me");
        Guid missing = Guid.CreateVersion7();

        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync($"/api/v1/todos/{missing}/recurrence")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync($"/api/v1/todos/{missing}/recurrence", token, ValidRecurrence())).StatusCode);

        // Weekly without weekdays is rejected.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/todos/{todoId}/recurrence", token, new
        {
            frequency = "Weekly",
            interval = 1,
            startLocal = "2026-12-02T09:00:00",
            timeZoneId = "UTC",
            generationPolicy = "OnSchedule"
        })).StatusCode);

        using HttpResponseMessage recurrence = await PostJsonAsync($"/api/v1/todos/{todoId}/recurrence", token, ValidRecurrence());
        Assert.Equal(HttpStatusCode.Created, recurrence.StatusCode);
        var createdRule = await recurrence.Content.ReadFromJsonAsync<RecurrenceBody>();

        // A second rule on the same todo conflicts.
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync($"/api/v1/todos/{todoId}/recurrence", token, ValidRecurrence())).StatusCode);

        // PATCH without If-Match is a concurrency conflict; with the version it succeeds.
        Assert.Equal(HttpStatusCode.Conflict, (await PatchJsonAsync($"/api/v1/todos/{todoId}/recurrence", token, new { status = "Active", timeZoneId = "UTC" })).StatusCode);
        using HttpRequestMessage pause = new(HttpMethod.Patch, $"/api/v1/todos/{todoId}/recurrence");
        pause.Headers.Add("X-XSRF-TOKEN", token);
        pause.Headers.IfMatch.ParseAdd($"W/\"{createdRule!.Version}\"");
        pause.Content = JsonContent.Create(new { status = "Active", timeZoneId = "UTC" });
        using HttpResponseMessage paused = await Client.SendAsync(pause);
        Assert.Equal(HttpStatusCode.OK, paused.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PatchJsonAsync($"/api/v1/todos/{missing}/recurrence", token, new { status = "Paused" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostJsonAsync($"/api/v1/todos/{todoId}/recurrence/stop", token, new { mode = "End" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync($"/api/v1/todos/{missing}/recurrence/stop", token, new { mode = "End" })).StatusCode);
    }

    private static object ValidRecurrence() => new
    {
        frequency = "Daily",
        interval = 1,
        startLocal = "2026-12-02T09:00:00",
        timeZoneId = "UTC",
        generationPolicy = "OnSchedule"
    };

    private async Task<Guid> CreateTodoAsync(string token, Guid workspaceId, string title)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/todos", token, new
        {
            title,
            description = (string?)null,
            priority = "Medium",
            workspaceId,
            dueAt = DateTimeOffset.UtcNow.AddDays(2).ToString("O"),
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return IdOf(response.Headers.Location!);
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PatchJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> DeleteAsync(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return await Client.SendAsync(request);
    }

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record RecurrenceBody(uint Version);
}
