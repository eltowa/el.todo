using System.Net;
using System.Net.Http.Json;

using Api.Domain.Scheduling;
using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Scheduling;

/// <summary>Covers reminder duplicate, limit, reschedule and cancel branches.</summary>
[Collection("Postgres")]
[Trait("Category", "Scheduling")]
public sealed class RemindersCoverageTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Duplicate_and_limit_branches()
    {
        await RegisterLoginAsync("rem-cov@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid todoId = await CreateTodoAsync(token);

        DateTimeOffset first = Factory.TimeProvider.UtcNow.AddDays(2);
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "Absolute", remindAt = first })).StatusCode);
        // The same absolute time is a duplicate.
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "Absolute", remindAt = first })).StatusCode);

        // Nine more distinct reminders reach the ten-reminder limit.
        for (int i = 3; i <= 11; i++)
        {
            DateTimeOffset at = Factory.TimeProvider.UtcNow.AddDays(i);
            Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "Absolute", remindAt = at })).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "Absolute", remindAt = Factory.TimeProvider.UtcNow.AddDays(20) })).StatusCode);
    }

    [Fact]
    public async Task Reschedule_and_cancel_branches()
    {
        await RegisterLoginAsync("rem-cov-update@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid todoId = await CreateTodoAsync(token, dueAt: Factory.TimeProvider.UtcNow.AddDays(5));

        using HttpResponseMessage created = await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "Absolute", remindAt = Factory.TimeProvider.UtcNow.AddDays(2) });
        Guid reminderId = IdOf(created.Headers.Location!);

        // A future time reschedules; a past time is rejected.
        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync($"/api/v1/todos/{todoId}/reminders/{reminderId}", token, new { remindAt = Factory.TimeProvider.UtcNow.AddDays(3) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PatchJsonAsync($"/api/v1/todos/{todoId}/reminders/{reminderId}", token, new { remindAt = Factory.TimeProvider.UtcNow.AddDays(-1) })).StatusCode);

        // Deleting is idempotent for unknown reminders.
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/todos/{todoId}/reminders/{Guid.CreateVersion7()}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/todos/{todoId}/reminders/{reminderId}", token)).StatusCode);
    }

    [Fact]
    public async Task Before_due_reschedule_and_non_scheduled_conflict()
    {
        await RegisterLoginAsync("rem-cov-before@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid todoId = await CreateTodoAsync(token, dueAt: Factory.TimeProvider.UtcNow.AddDays(5));

        using HttpResponseMessage created = await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "BeforeDue", offsetMinutes = 60 });
        Guid reminderId = IdOf(created.Headers.Location!);

        // Rescheduling a before-due reminder uses the todo's due date and the offset.
        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync($"/api/v1/todos/{todoId}/reminders/{reminderId}", token, new { offsetMinutes = 120 })).StatusCode);

        // A reminder that is no longer scheduled cannot be edited.
        await using (AppDbContext db = DbFixture.CreateContext())
        {
            Reminder reminder = await db.Reminders.FirstAsync(row => row.Id == reminderId, TestContext.Current.CancellationToken);
            reminder.Claim("worker", Factory.TimeProvider.UtcNow.AddMinutes(2));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        Assert.Equal(HttpStatusCode.Conflict, (await PatchJsonAsync($"/api/v1/todos/{todoId}/reminders/{reminderId}", token, new { offsetMinutes = 30 })).StatusCode);
    }

    [Fact]
    public async Task Personal_todo_reminders_are_hidden_from_other_users()
    {
        await RegisterLoginAsync("rem-cov-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid todoId = await CreateTodoAsync(token);

        using HttpClient outsider = await RegisterLoginClientAsync("rem-cov-outsider@example.com");
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/v1/todos/{todoId}/reminders")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/v1/todos/{Guid.CreateVersion7()}/reminders")).StatusCode);
        outsider.Dispose();
    }

    private async Task<Guid> CreateTodoAsync(string token, DateTimeOffset? dueAt = null)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/todos", token, new
        {
            title = "Reminder coverage",
            description = (string?)null,
            priority = "Medium",
            workspaceId = (Guid?)null,
            dueAt,
        });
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

    private async Task<HttpClient> RegisterLoginClientAsync(string email)
    {
        HttpClient client = Factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = true,
        });
        using HttpResponseMessage registered = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = "Strong Password 123", displayName = "Outsider" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        string confirm = Factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = registration!.UserId, token = confirm });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        using HttpResponseMessage login = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email, password = "Strong Password 123", persistent = false });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record RegisterResponse(Guid UserId);
}
