using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Scheduling;

[Collection("Postgres")]
[Trait("Category", "Scheduling")]
public sealed class SchedulingTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Recurrence_create_get_duplicate_and_stop()
    {
        await RegisterLoginAsync("sched-recurrence@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateTodoAsync(token, "Recurring");
        Guid todoId = IdOf(created.Headers.Location!);

        using HttpResponseMessage recurrence = await PostJsonAsync($"/api/v1/todos/{todoId}/recurrence", token, new
        {
            frequency = "Weekly",
            interval = 1,
            byWeekdays = new short[] { 1, 3 },
            byMonthDay = (short?)null,
            startLocal = new DateTime(2026, 12, 7, 9, 0, 0, DateTimeKind.Unspecified),
            timeZoneId = "Asia/Ho_Chi_Minh",
            endsOn = (DateOnly?)null,
            maxOccurrences = (int?)null,
            generationPolicy = "OnSchedule"
        });
        Assert.Equal(HttpStatusCode.Created, recurrence.StatusCode);

        using HttpResponseMessage duplicate = await PostJsonAsync($"/api/v1/todos/{todoId}/recurrence", token, new
        {
            frequency = "Daily",
            interval = 1,
            byWeekdays = (short[]?)null,
            byMonthDay = (short?)null,
            startLocal = new DateTime(2026, 12, 7, 9, 0, 0, DateTimeKind.Unspecified),
            timeZoneId = "Asia/Ho_Chi_Minh",
            endsOn = (DateOnly?)null,
            maxOccurrences = (int?)null,
            generationPolicy = "OnSchedule"
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        using HttpResponseMessage get = await Client.GetAsync($"/api/v1/todos/{todoId}/recurrence");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);

        using HttpResponseMessage stop = await PostJsonAsync($"/api/v1/todos/{todoId}/recurrence/stop", token, new { mode = "Pause" });
        Assert.Equal(HttpStatusCode.NoContent, stop.StatusCode);
        using HttpResponseMessage stopAgain = await PostJsonAsync($"/api/v1/todos/{todoId}/recurrence/stop", token, new { mode = "Pause" });
        Assert.Equal(HttpStatusCode.NoContent, stopAgain.StatusCode);
    }

    [Fact]
    public async Task Reminder_before_due_create_duplicate_and_delete()
    {
        await RegisterLoginAsync("sched-reminder@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage createTodo = Post("/api/v1/todos", token);
        createTodo.Content = JsonContent.Create(new { title = "With due", priority = "Medium", dueAt = new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero) });
        using HttpResponseMessage todo = await Client.SendAsync(createTodo);
        Guid todoId = IdOf(todo.Headers.Location!);

        using HttpResponseMessage reminder = await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "BeforeDue", offsetMinutes = 60, remindAt = (DateTimeOffset?)null, recipientUserId = (Guid?)null });
        Assert.Equal(HttpStatusCode.Created, reminder.StatusCode);
        Guid reminderId = IdOf(reminder.Headers.Location!);

        using HttpResponseMessage duplicate = await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "BeforeDue", offsetMinutes = 60, remindAt = (DateTimeOffset?)null, recipientUserId = (Guid?)null });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        using HttpResponseMessage list = await Client.GetAsync($"/api/v1/todos/{todoId}/reminders");
        Assert.Contains("BeforeDue", await list.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        using HttpRequestMessage delete = new(HttpMethod.Delete, $"/api/v1/todos/{todoId}/reminders/{reminderId}");
        delete.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage deleted = await Client.SendAsync(delete);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        await using AppDbContext db = DbFixture.CreateContext();
        Assert.Equal(Api.Domain.Scheduling.ReminderStatus.Cancelled,
            (await db.Reminders.AsNoTracking().SingleAsync(r => r.Id == reminderId, TestContext.Current.CancellationToken)).Status);
    }

    [Fact]
    public async Task Absolute_reminder_in_the_past_is_rejected()
    {
        await RegisterLoginAsync("sched-past@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage todo = await CreateTodoAsync(token, "Past reminder");
        Guid todoId = IdOf(todo.Headers.Location!);

        using HttpResponseMessage response = await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new
        {
            kind = "Absolute",
            remindAt = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero),
            offsetMinutes = (int?)null,
            recipientUserId = (Guid?)null
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("reminder_in_past", problem!.Code);
    }

    private async Task<HttpResponseMessage> CreateTodoAsync(string token, string title)
    {
        using HttpRequestMessage request = Post("/api/v1/todos", token);
        request.Content = JsonContent.Create(new { title, priority = "Medium" });
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body)
    {
        using HttpRequestMessage request = Post(path, token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private static HttpRequestMessage Post(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return request;
    }

    private static Guid IdOf(Uri location) =>
        Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record Problem(string Code);
}
