using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Scheduling;

/// <summary>Covers recurrence creation validation, missing rules and workspace audit branches.</summary>
[Collection("Postgres")]
[Trait("Category", "Scheduling")]
public sealed class RecurrenceCoverageTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Create_validation_and_archived_branches()
    {
        await RegisterLoginAsync("rec-cov-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid todoId = IdOf((await PostJsonAsync(
            "/api/v1/todos", token, new { title = "Recurring", description = (string?)null, priority = "Medium" })).Headers.Location!);

        // Unknown time zone, frequency and generation policy are rejected.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostRecurrenceAsync(
            todoId, token, ValidRecurrence() with { TimeZoneId = "Mars/Olympus" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostRecurrenceAsync(
            todoId, token, ValidRecurrence() with { Frequency = "Wizard" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostRecurrenceAsync(
            todoId, token, ValidRecurrence() with { GenerationPolicy = "Whenever" })).StatusCode);

        // An archived todo cannot gain a recurrence rule.
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(
            $"/api/v1/todos/{todoId}/archive", token, new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostRecurrenceAsync(todoId, token, ValidRecurrence())).StatusCode);
    }

    [Fact]
    public async Task Update_and_stop_without_a_rule()
    {
        await RegisterLoginAsync("rec-cov-missing@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid todoId = IdOf((await PostJsonAsync(
            "/api/v1/todos", token, new { title = "No rule", description = (string?)null, priority = "Medium" })).Headers.Location!);

        Assert.Equal(HttpStatusCode.NotFound, (await PatchAsync(
            $"/api/v1/todos/{todoId}/recurrence", token, null, new { status = "Active" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostJsonAsync(
            $"/api/v1/todos/{todoId}/recurrence/stop", token, new { mode = "Pause" })).StatusCode);
    }

    [Fact]
    public async Task Workspace_recurrence_update_and_stop()
    {
        await RegisterLoginAsync("rec-cov-ws@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = IdOf((await PostJsonAsync(
            "/api/v1/workspaces", token, new { name = "Recurrence WS", description = (string?)null })).Headers.Location!);
        Guid todoId = IdOf((await PostJsonAsync(
            "/api/v1/todos", token,
            new { title = "Workspace recurring", description = (string?)null, priority = "Medium", workspaceId })).Headers.Location!);

        using HttpResponseMessage created = await PostRecurrenceAsync(todoId, token, ValidRecurrence());
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var body = await created.Content.ReadFromJsonAsync<RecurrenceBody>();

        // Resuming and changing the time zone succeeds.
        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(
            $"/api/v1/todos/{todoId}/recurrence", token, $"W/\"{body!.Version}\"",
            new { status = "Active", timeZoneId = "UTC" })).StatusCode);

        // Ending the rule stops it; a second stop is a no-op.
        Assert.Equal(HttpStatusCode.NoContent, (await PostJsonAsync(
            $"/api/v1/todos/{todoId}/recurrence/stop", token, new { mode = "End" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostJsonAsync(
            $"/api/v1/todos/{todoId}/recurrence/stop", token, new { mode = "End" })).StatusCode);
    }

    private static RecurrenceRequest ValidRecurrence() => new(
        "Daily", 1, null, null, new DateTime(2026, 12, 7, 9, 0, 0, DateTimeKind.Unspecified), "UTC", null, null, "OnSchedule");

    private Task<HttpResponseMessage> PostRecurrenceAsync(Guid todoId, string token, RecurrenceRequest request)
        => PostJsonAsync($"/api/v1/todos/{todoId}/recurrence", token, request);

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PatchAsync(string path, string token, string? etag, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        if (etag is not null) request.Headers.TryAddWithoutValidation("If-Match", etag);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record RecurrenceRequest(
        string Frequency,
        int Interval,
        short[]? ByWeekdays,
        short? ByMonthDay,
        DateTime StartLocal,
        string TimeZoneId,
        DateOnly? EndsOn,
        int? MaxOccurrences,
        string GenerationPolicy);

    private sealed record RecurrenceBody(Guid Id, uint Version);
}
