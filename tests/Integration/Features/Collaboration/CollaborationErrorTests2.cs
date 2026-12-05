using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Collaboration;

/// <summary>Covers comment moderation, subtask and assignment branches.</summary>
[Collection("Postgres")]
[Trait("Category", "Collaboration")]
public sealed class CollaborationErrorTests2(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Comment_moderation_and_validation()
    {
        Guid ownerId = await RegisterLoginAsync("collab-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(ownerToken);
        Guid todoId = await CreateTodoAsync(ownerToken, workspaceId);

        // Body too long.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/todos/{todoId}/comments", ownerToken, new { body = new string('x', 5001) })).StatusCode);

        using HttpResponseMessage created = await PostJsonAsync($"/api/v1/todos/{todoId}/comments", ownerToken, new { body = "note" });
        Guid commentId = IdOf(created.Headers.Location!);

        // A different member cannot edit or delete someone else's comment.
        using HttpClient member = await RegisterLoginClientAsync("collab-member@example.com");
        Guid memberId = await UserIdAsync("collab-member@example.com");
        await SeedMembershipAsync(workspaceId, memberId, "Member");
        string memberToken = await IssueAntiforgeryTokenAsync(member);

        HttpStatusCode editStatus = (await PatchJsonAsync($"/api/v1/todos/{todoId}/comments/{commentId}", memberToken, new { body = "hijack" }, member)).StatusCode;
        Assert.True(editStatus is HttpStatusCode.Forbidden or HttpStatusCode.NotFound);
        HttpStatusCode deleteStatus = (await DeleteAsync($"/api/v1/todos/{todoId}/comments/{commentId}", memberToken, member)).StatusCode;
        Assert.True(deleteStatus is HttpStatusCode.Forbidden or HttpStatusCode.NotFound);

        // The author can delete.
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/todos/{todoId}/comments/{commentId}", ownerToken)).StatusCode);
        member.Dispose();
    }

    [Fact]
    public async Task Subtask_branches()
    {
        await RegisterLoginAsync("collab-sub@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid todoId = await CreateTodoAsync(token, workspaceId);

        using HttpResponseMessage first = await PostJsonAsync($"/api/v1/todos/{todoId}/subtasks", token, new { title = "one" });
        Guid firstId = IdOf(first.Headers.Location!);
        using HttpResponseMessage second = await PostJsonAsync($"/api/v1/todos/{todoId}/subtasks", token, new { title = "two" });
        Guid secondId = IdOf(second.Headers.Location!);

        using HttpResponseMessage list = await Client.GetAsync($"/api/v1/todos/{todoId}/subtasks");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);

        // Completing then editing a subtask is rejected.
        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync($"/api/v1/todos/{todoId}/subtasks/{firstId}", token, new { isCompleted = true })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PatchJsonAsync($"/api/v1/todos/{todoId}/subtasks/{firstId}", token, new { title = "nope" })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/todos/{todoId}/subtasks/{secondId}", token)).StatusCode);
    }

    [Fact]
    public async Task Assignment_branches()
    {
        Guid ownerId = await RegisterLoginAsync("collab-assign@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid todoId = await CreateTodoAsync(token, workspaceId);

        using HttpClient member = await RegisterLoginClientAsync("collab-assignee@example.com");
        Guid memberId = await UserIdAsync("collab-assignee@example.com");
        await SeedMembershipAsync(workspaceId, memberId, "Member");

        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync($"/api/v1/todos/{todoId}/assignees", token, new { userId = memberId })).StatusCode);
        // Assigning again conflicts.
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync($"/api/v1/todos/{todoId}/assignees", token, new { userId = memberId })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/todos/{todoId}/assignees/{memberId}", token)).StatusCode);
        // Self-assignment.
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync($"/api/v1/todos/{todoId}/assignees", token, new { userId = ownerId })).StatusCode);
        member.Dispose();
    }

    private async Task<Guid> CreateWorkspaceAsync(string token)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Collab WS", description = (string?)null });
        return IdOf(response.Headers.Location!);
    }

    private async Task<Guid> CreateTodoAsync(string token, Guid workspaceId)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/todos", token, new { title = "Collab task", description = (string?)null, priority = "Medium", workspaceId });
        return IdOf(response.Headers.Location!);
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PatchJsonAsync(
        string path,
        string token,
        object body,
        HttpClient? client = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await (client ?? Client).SendAsync(request);
    }

    private async Task<HttpResponseMessage> DeleteAsync(
        string path,
        string token,
        HttpClient? client = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return await (client ?? Client).SendAsync(request);
    }

    private async Task<HttpClient> RegisterLoginClientAsync(string email)
    {
        HttpClient client = Factory.CreateClient(new WebApplicationFactoryClientOptions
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
        await using AppDbContext db = DbFixture.CreateContext();
        return await db.Users.AsNoTracking().Where(user => user.Email == email).Select(user => user.Id).FirstAsync(TestContext.Current.CancellationToken);
    }

    private async Task SeedMembershipAsync(Guid workspaceId, Guid userId, string role)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO app.workspace_members (id, workspace_id, user_id, role, status, joined_at) VALUES ({0}, {1}, {2}, {3}, 'Active', now())",
            new object[] { Guid.CreateVersion7(), workspaceId, userId, role },
            TestContext.Current.CancellationToken);
    }

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private static async Task<string> IssueAntiforgeryTokenAsync(HttpClient client)
    {
        using HttpResponseMessage response = await client.GetAsync("/api/v1/auth/antiforgery");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
        return body!.Token;
    }

    private sealed record RegisterResponse(Guid UserId);
    private sealed record AntiforgeryResponse(string Token);
}
