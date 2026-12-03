using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Todos;

/// <summary>Covers subtask permission, archive and completion branches.</summary>
[Collection("Postgres")]
[Trait("Category", "Todos")]
public sealed class SubtasksCoverageTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Guest_cannot_create_update_or_reorder_subtasks()
    {
        await RegisterLoginAsync("sub-guest-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid todoId = await CreateWorkspaceTodoAsync(token, workspaceId);
        Guid guestId = await SeedMemberAsync(workspaceId, "sub-guest@example.com", "Guest");

        // Assign the guest so they can view the todo but not edit it.
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(
            $"/api/v1/todos/{todoId}/assignees", token, new { userId = guestId })).StatusCode);

        using HttpClient guest = await LoginClientAsync("sub-guest@example.com");
        string guestToken = await IssueAntiforgeryTokenAsync(guest);

        Assert.Equal(HttpStatusCode.Forbidden, (await PostJsonAsync(
            $"/api/v1/todos/{todoId}/subtasks", guestToken, new { title = "nope" }, guest)).StatusCode);

        // The owner creates a subtask the guest can see.
        using HttpResponseMessage created = await PostJsonAsync(
            $"/api/v1/todos/{todoId}/subtasks", token, new { title = "step" });
        Guid subtaskId = IdOf(created.Headers.Location!);

        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/api/v1/todos/{todoId}/subtasks")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PatchJsonAsync(
            $"/api/v1/todos/{todoId}/subtasks/{subtaskId}", guestToken, new { title = "nope" }, guest)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await DeleteAsync(
            $"/api/v1/todos/{todoId}/subtasks/{subtaskId}", guestToken, guest)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutJsonAsync(
            $"/api/v1/todos/{todoId}/subtasks/order", guestToken, new { ids = new[] { subtaskId } }, guest)).StatusCode);
    }

    [Fact]
    public async Task Archived_todo_rejects_subtask_create_and_update()
    {
        await RegisterLoginAsync("sub-arch-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid todoId = IdOf((await CreateTodoAsync(token)).Headers.Location!);
        Guid subtaskId = IdOf((await PostJsonAsync(
            $"/api/v1/todos/{todoId}/subtasks", token, new { title = "step" })).Headers.Location!);

        Assert.Equal(HttpStatusCode.OK, (await PostAsync($"/api/v1/todos/{todoId}/archive", token, new { })).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync(
            $"/api/v1/todos/{todoId}/subtasks", token, new { title = "late" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PatchJsonAsync(
            $"/api/v1/todos/{todoId}/subtasks/{subtaskId}", token, new { title = "late" })).StatusCode);
    }

    [Fact]
    public async Task Completion_and_reopen_branches()
    {
        await RegisterLoginAsync("sub-complete@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid todoId = IdOf((await CreateTodoAsync(token)).Headers.Location!);
        Guid subtaskId = IdOf((await PostJsonAsync(
            $"/api/v1/todos/{todoId}/subtasks", token, new { title = "step" })).Headers.Location!);

        // Completing twice is idempotent.
        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync(
            $"/api/v1/todos/{todoId}/subtasks/{subtaskId}", token, new { isCompleted = true })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync(
            $"/api/v1/todos/{todoId}/subtasks/{subtaskId}", token, new { isCompleted = true })).StatusCode);

        // Reopening is allowed once, then idempotent.
        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync(
            $"/api/v1/todos/{todoId}/subtasks/{subtaskId}", token, new { isCompleted = false })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync(
            $"/api/v1/todos/{todoId}/subtasks/{subtaskId}", token, new { isCompleted = false })).StatusCode);

        // An empty title is a validation error.
        Assert.Equal(HttpStatusCode.BadRequest, (await PatchJsonAsync(
            $"/api/v1/todos/{todoId}/subtasks/{subtaskId}", token, new { title = "" })).StatusCode);
    }

    private async Task<HttpResponseMessage> CreateTodoAsync(string token)
    {
        return await PostJsonAsync("/api/v1/todos", token, new
        {
            title = "Subtask coverage",
            description = (string?)null,
            priority = "Medium",
            workspaceId = (Guid?)null,
        });
    }

    private async Task<Guid> CreateWorkspaceAsync(string token)
    {
        using HttpResponseMessage response = await PostJsonAsync(
            "/api/v1/workspaces", token, new { name = "Subtask WS", description = (string?)null });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return IdOf(response.Headers.Location!);
    }

    private async Task<Guid> CreateWorkspaceTodoAsync(string token, Guid workspaceId)
    {
        using HttpResponseMessage response = await PostJsonAsync(
            "/api/v1/todos", token,
            new { title = "Subtask workspace", description = (string?)null, priority = "Medium", workspaceId });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return IdOf(response.Headers.Location!);
    }

    private async Task<Guid> SeedMemberAsync(Guid workspaceId, string email, string role)
    {
        using HttpResponseMessage registered = await Client.PostAsJsonAsync(
            "/api/v1/auth/register", new { email, password = "Strong Password 123", displayName = "Member" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var body = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        Guid userId = body!.UserId;
        string confirmation = Factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await Client.PostAsJsonAsync(
            "/api/v1/auth/confirm-email", new { userId, token = confirmation });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);

        await using AppDbContext db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO app.workspace_members (id, workspace_id, user_id, role, status, joined_at) VALUES ({0}, {1}, {2}, {3}, 'Active', now())",
            new object[] { Guid.CreateVersion7(), workspaceId, userId, role },
            TestContext.Current.CancellationToken);
        return userId;
    }

    private async Task<HttpClient> LoginClientAsync(string email)
    {
        HttpClient client = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = true,
        });
        using HttpResponseMessage login = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = "Strong Password 123", persistent = false });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private async Task<string> IssueAntiforgeryTokenAsync(HttpClient client)
    {
        using HttpResponseMessage response = await client.GetAsync("/api/v1/auth/antiforgery");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
        return body!.Token;
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body, HttpClient? client = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await (client ?? Client).SendAsync(request);
    }

    private async Task<HttpResponseMessage> PostAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PatchJsonAsync(string path, string token, object body, HttpClient? client = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await (client ?? Client).SendAsync(request);
    }

    private async Task<HttpResponseMessage> PutJsonAsync(string path, string token, object body, HttpClient? client = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await (client ?? Client).SendAsync(request);
    }

    private async Task<HttpResponseMessage> DeleteAsync(string path, string token, HttpClient? client = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return await (client ?? Client).SendAsync(request);
    }

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);
}
