using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Scheduling;

/// <summary>Second batch of scheduling branches: reminder update/delete and recurrence reads.</summary>
[Collection("Postgres")]
[Trait("Category", "Scheduling")]
public sealed class SchedulingErrorTests2(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Reminder_lifecycle_branches()
    {
        await RegisterLoginAsync("sched2-rem@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid todoId = await CreateTodoAsync(token, workspaceId);

        using HttpResponseMessage absolute = await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "Absolute", remindAt = DateTimeOffset.UtcNow.AddDays(3).ToString("O") });
        Assert.Equal(HttpStatusCode.Created, absolute.StatusCode);
        Guid reminderId = IdOf(absolute.Headers.Location!);

        using HttpResponseMessage list = await Client.GetAsync($"/api/v1/todos/{todoId}/reminders");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync($"/api/v1/todos/{todoId}/reminders/{reminderId}", token, new { offsetMinutes = 15 })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/todos/{todoId}/reminders/{reminderId}", token)).StatusCode);
    }

    [Fact]
    public async Task Recurrence_read_branches()
    {
        await RegisterLoginAsync("sched2-rec@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid todoId = await CreateTodoAsync(token, workspaceId);

        using HttpResponseMessage created = await PostJsonAsync($"/api/v1/todos/{todoId}/recurrence", token, new
        {
            frequency = "Daily",
            interval = 1,
            startLocal = "2026-12-02T09:00:00",
            timeZoneId = "UTC",
            generationPolicy = "OnSchedule"
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var body = await created.Content.ReadFromJsonAsync<RecurrenceBody>();

        using HttpResponseMessage get = await Client.GetAsync($"/api/v1/todos/{todoId}/recurrence");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);

        // Invalid time zone with a valid ETag.
        using HttpRequestMessage invalidTz = Patch($"/api/v1/todos/{todoId}/recurrence", token);
        invalidTz.Headers.IfMatch.ParseAdd($"W/\"{body!.Version}\"");
        invalidTz.Content = JsonContent.Create(new { timeZoneId = "Mars/Olympus" });
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.SendAsync(invalidTz)).StatusCode);
    }

    private async Task<Guid> CreateWorkspaceAsync(string token)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Sched2 WS", description = (string?)null });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return IdOf(response.Headers.Location!);
    }

    private async Task<Guid> CreateTodoAsync(string token, Guid workspaceId)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/todos", token, new
        {
            title = "Sched task",
            description = (string?)null,
            priority = "Medium",
            workspaceId,
            dueAt = DateTimeOffset.UtcNow.AddDays(2).ToString("O"),
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return IdOf(response.Headers.Location!);
    }

    private static HttpRequestMessage Patch(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return request;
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
