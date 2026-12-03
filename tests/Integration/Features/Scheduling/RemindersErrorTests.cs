using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Scheduling;

/// <summary>Covers the reminder creation validation and recipient-permission branches.</summary>
[Collection("Postgres")]
[Trait("Category", "Scheduling")]
public sealed class RemindersErrorTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Reminder_create_validation()
    {
        await RegisterLoginAsync("rem-create@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid todoId = await CreateTodoAsync(token, workspaceId, dueAt: null);

        // BeforeDue without a due date.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "BeforeDue", offsetMinutes = 30 })).StatusCode);
        // Absolute without a time.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "Absolute" })).StatusCode);
        // Unknown kind.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "Whenever" })).StatusCode);
        // Valid absolute.
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "Absolute", remindAt = DateTimeOffset.UtcNow.AddDays(4).ToString("O") })).StatusCode);
    }

    [Fact]
    public async Task Reminder_before_due_and_archived()
    {
        await RegisterLoginAsync("rem-before@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid todoId = await CreateTodoAsync(token, workspaceId, dueAt: DateTimeOffset.UtcNow.AddDays(2));

        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "BeforeDue", offsetMinutes = 60 })).StatusCode);
        using HttpResponseMessage list = await Client.GetAsync($"/api/v1/todos/{todoId}/reminders");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);

        // Archived todos reject reminders.
        using HttpRequestMessage archive = new(HttpMethod.Post, $"/api/v1/todos/{todoId}/archive");
        archive.Headers.Add("X-XSRF-TOKEN", token);
        Assert.Equal(HttpStatusCode.OK, (await Client.SendAsync(archive)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "BeforeDue", offsetMinutes = 60 })).StatusCode);
    }

    [Fact]
    public async Task Reminder_for_another_recipient_requires_assignment()
    {
        await RegisterLoginAsync("rem-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid todoId = await CreateTodoAsync(token, workspaceId, dueAt: null);

        using HttpClient member = await RegisterLoginClientAsync("rem-recipient@example.com");
        Guid memberId = await UserIdAsync("rem-recipient@example.com");
        await SeedMembershipAsync(workspaceId, memberId, "Member");

        // Not assigned to the recipient -> forbidden.
        Assert.Equal(HttpStatusCode.Forbidden, (await PostJsonAsync($"/api/v1/todos/{todoId}/reminders", token, new { kind = "Absolute", remindAt = DateTimeOffset.UtcNow.AddDays(1).ToString("O"), recipientUserId = memberId })).StatusCode);
        member.Dispose();
    }

    private async Task<Guid> CreateWorkspaceAsync(string token)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Rem WS", description = (string?)null });
        return IdOf(response.Headers.Location!);
    }

    private async Task<Guid> CreateTodoAsync(string token, Guid workspaceId, DateTimeOffset? dueAt)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/todos", token, new
        {
            title = "Reminder task",
            description = (string?)null,
            priority = "Medium",
            workspaceId,
            dueAt = dueAt?.ToString("O"),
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

    private async Task<HttpClient> RegisterLoginClientAsync(string email)
    {
        HttpClient client = Factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = true,
        });
        using HttpResponseMessage registered = await client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = "Strong Password 123", displayName = "Second User" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        string confirm = Factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await client.PostAsJsonAsync("/api/v1/auth/confirm-email", new { userId = registration!.UserId, token = confirm });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        using HttpResponseMessage login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "Strong Password 123", persistent = false });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private async Task<Guid> UserIdAsync(string email)
    {
        await using var db = DbFixture.CreateContext();
        return await db.Users.AsNoTracking()
            .Where(user => user.Email == email)
            .Select(user => user.Id)
            .FirstAsync(TestContext.Current.CancellationToken);
    }

    private async Task SeedMembershipAsync(Guid workspaceId, Guid userId, string role)
    {
        await using var db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO app.workspace_members (id, workspace_id, user_id, role, status, joined_at) VALUES ({0}, {1}, {2}, {3}, 'Active', now())",
            new object[] { Guid.CreateVersion7(), workspaceId, userId, role },
            TestContext.Current.CancellationToken);
    }

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record RegisterResponse(Guid UserId);
}
