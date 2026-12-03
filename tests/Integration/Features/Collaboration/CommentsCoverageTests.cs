using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Collaboration;

/// <summary>Covers comment mention, moderation and visibility branches.</summary>
[Collection("Postgres")]
[Trait("Category", "Collaboration")]
public sealed class CommentsCoverageTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Guest_mentions_require_assignment_and_mention_limit()
    {
        Guid ownerId = await RegisterLoginAsync("cmt-cov-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid todoId = await CreateWorkspaceTodoAsync(token, workspaceId);

        Guid guestId = await SeedMemberAsync(workspaceId, "cmt-cov-guest@example.com", "Guest");
        Guid memberId = await SeedMemberAsync(workspaceId, "cmt-cov-member@example.com", "Member");

        // A guest who is not assigned cannot be mentioned.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(
            $"/api/v1/todos/{todoId}/comments", token,
            new { body = "hello", mentionedUserIds = new[] { guestId } })).StatusCode);

        // Too many mentions are rejected before membership is checked.
        Guid[] tooMany = Enumerable.Range(0, 21).Select(_ => Guid.CreateVersion7()).ToArray();
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(
            $"/api/v1/todos/{todoId}/comments", token,
            new { body = "hello", mentionedUserIds = tooMany })).StatusCode);

        // Assign the guest, then the mention succeeds.
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(
            $"/api/v1/todos/{todoId}/assignees", token, new { userId = guestId })).StatusCode);
        using HttpResponseMessage commented = await PostJsonAsync(
            $"/api/v1/todos/{todoId}/comments", token,
            new { body = "hi guest", mentionedUserIds = new[] { guestId, memberId } });
        Assert.Equal(HttpStatusCode.Created, commented.StatusCode);

        // A non-member cannot read the comment list.
        using HttpClient outsider = await RegisterLoginClientAsync("cmt-cov-outsider@example.com");
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/v1/todos/{todoId}/comments")).StatusCode);
        outsider.Dispose();
    }

    [Fact]
    public async Task Only_author_or_moderator_can_edit_and_delete()
    {
        await RegisterLoginAsync("cmt-mod-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid todoId = await CreateWorkspaceTodoAsync(token, workspaceId);

        Guid authorId = await SeedMemberAsync(workspaceId, "cmt-mod-author@example.com", "Member");
        _ = await SeedMemberAsync(workspaceId, "cmt-mod-other@example.com", "Member");

        using HttpClient author = await LoginClientAsync("cmt-mod-author@example.com");
        string authorToken = await IssueAntiforgeryTokenAsync(author);
        using HttpResponseMessage created = await PostJsonAsync(
            $"/api/v1/todos/{todoId}/comments", authorToken, new { body = "author body" }, author);
        Guid commentId = IdOf(created.Headers.Location!);
        Assert.Equal(authorId, await CommentAuthorIdAsync(commentId));

        // A different member cannot edit or delete the comment.
        using HttpClient other = await LoginClientAsync("cmt-mod-other@example.com");
        string otherToken = await IssueAntiforgeryTokenAsync(other);
        Assert.Equal(HttpStatusCode.Forbidden, (await PatchJsonAsync(
            $"/api/v1/todos/{todoId}/comments/{commentId}", otherToken, new { body = "hijack" }, other)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await DeleteAsync(
            $"/api/v1/todos/{todoId}/comments/{commentId}", otherToken, other)).StatusCode);

        // An invalid mention is rejected on edit.
        Assert.Equal(HttpStatusCode.BadRequest, (await PatchJsonAsync(
            $"/api/v1/todos/{todoId}/comments/{commentId}", token,
            new { body = "edited", mentionedUserIds = new[] { Guid.CreateVersion7() } })).StatusCode);
        // A missing comment is not found.
        Assert.Equal(HttpStatusCode.NotFound, (await PatchJsonAsync(
            $"/api/v1/todos/{todoId}/comments/{Guid.CreateVersion7()}", token, new { body = "x" })).StatusCode);

        // The owner moderates the edit and delete.
        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync(
            $"/api/v1/todos/{todoId}/comments/{commentId}", token, new { body = "moderated" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync(
            $"/api/v1/todos/{todoId}/comments/{commentId}", token)).StatusCode);
    }

    private async Task<Guid> CreateWorkspaceAsync(string token)
    {
        using HttpResponseMessage response = await PostJsonAsync(
            "/api/v1/workspaces", token, new { name = "Comment Coverage WS", description = (string?)null });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return IdOf(response.Headers.Location!);
    }

    private async Task<Guid> CreateWorkspaceTodoAsync(string token, Guid workspaceId)
    {
        using HttpResponseMessage response = await PostJsonAsync(
            "/api/v1/todos", token,
            new { title = "Comment coverage", description = (string?)null, priority = "Medium", workspaceId });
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

        // Confirm the email so the seeded member can log in.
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

    private async Task<Guid> CommentAuthorIdAsync(Guid commentId)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        return await db.TodoComments.AsNoTracking()
            .Where(comment => comment.Id == commentId)
            .Select(comment => comment.AuthorUserId)
            .FirstAsync(TestContext.Current.CancellationToken);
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

    private async Task<HttpClient> RegisterLoginClientAsync(string email)
    {
        HttpClient client = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = true,
        });
        using HttpResponseMessage registered = await client.PostAsJsonAsync(
            "/api/v1/auth/register", new { email, password = "Strong Password 123", displayName = "Outsider" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        string confirm = Factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await client.PostAsJsonAsync(
            "/api/v1/auth/confirm-email", new { userId = registration!.UserId, token = confirm });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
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

    private async Task<HttpResponseMessage> PatchJsonAsync(string path, string token, object body, HttpClient? client = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, path);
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
