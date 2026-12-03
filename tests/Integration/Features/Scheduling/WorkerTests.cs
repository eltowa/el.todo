using System.Net;
using System.Net.Http.Json;

using Api.Domain.Notifications;
using Api.Domain.Scheduling;
using Api.Features.Scheduling.Workers;
using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Integration.Features.Scheduling;

[Collection("Postgres")]
[Trait("Category", "Workers")]
public sealed class WorkerTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Recurrence_worker_generates_a_due_occurrence_once()
    {
        await RegisterLoginAsync("worker-recurrence@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage todo = await CreateTodoAsync(token, "Recurring source");
        Guid todoId = IdOf(todo.Headers.Location!);

        using HttpResponseMessage recurrence = await PostJsonAsync($"/api/v1/todos/{todoId}/recurrence", token, new
        {
            frequency = "Daily",
            interval = 1,
            byWeekdays = (short[]?)null,
            byMonthDay = (short?)null,
            startLocal = new DateTime(2026, 11, 1, 9, 0, 0, DateTimeKind.Unspecified),
            timeZoneId = "UTC",
            endsOn = (DateOnly?)null,
            maxOccurrences = (int?)null,
            generationPolicy = "OnSchedule"
        });
        Assert.Equal(HttpStatusCode.Created, recurrence.StatusCode);

        DateTimeOffset dueAt = new(Factory.TimeProvider.UtcNow.UtcDateTime.Date.AddHours(9), TimeSpan.Zero);
        await using (AppDbContext db = DbFixture.CreateContext())
        {
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE app.recurrence_rules SET next_occurrence_utc = {0}",
                new object[] { dueAt },
                TestContext.Current.CancellationToken);
        }

        using IServiceScope scope = Factory.Services.CreateScope();
        GenerateRecurringTodosService service = scope.ServiceProvider.GetRequiredService<GenerateRecurringTodosService>();
        int generated = await service.RunOnceAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, generated);

        await using (AppDbContext db = DbFixture.CreateContext())
        {
            Assert.Equal(1, await db.ScheduledOccurrences.CountAsync(
                o => o.Status == ScheduledOccurrenceStatus.Generated, TestContext.Current.CancellationToken));
        }

        int secondRun = await service.RunOnceAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, secondRun);
    }

    [Fact]
    public async Task Reminder_worker_sends_a_due_reminder_once()
    {
        Guid userId = await RegisterLoginAsync("worker-reminder@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage createTodo = Post("/api/v1/todos", token);
        createTodo.Content = JsonContent.Create(new { title = "Remind me", priority = "Medium", dueAt = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero) });
        using HttpResponseMessage todo = await Client.SendAsync(createTodo);
        Guid todoId = IdOf(todo.Headers.Location!);

        using HttpResponseMessage reminder = await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "BeforeDue", offsetMinutes = 60, remindAt = (DateTimeOffset?)null, recipientUserId = (Guid?)null });
        Assert.Equal(HttpStatusCode.Created, reminder.StatusCode);

        await using (AppDbContext db = DbFixture.CreateContext())
        {
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE app.reminders SET remind_at_utc = {0}",
                new object[] { Factory.TimeProvider.UtcNow.AddMinutes(-1) },
                TestContext.Current.CancellationToken);
        }

        using IServiceScope scope = Factory.Services.CreateScope();
        ProcessRemindersService service = scope.ServiceProvider.GetRequiredService<ProcessRemindersService>();
        int sent = await service.RunOnceAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, sent);

        await using (AppDbContext db = DbFixture.CreateContext())
        {
            Assert.Equal(1, await db.Reminders.CountAsync(r => r.Status == ReminderStatus.Sent, TestContext.Current.CancellationToken));
            Assert.Equal(1, await db.Notifications.CountAsync(n => n.RecipientUserId == userId && n.Category == NotificationCategory.ReminderDue, TestContext.Current.CancellationToken));
        }

        int secondRun = await service.RunOnceAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, secondRun);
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
}
