using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Collaboration;

/// <summary>Covers the comment edit/delete/moderation and mention branches.</summary>
[Collection("Postgres")]
[Trait("Category", "Collaboration")]
public sealed class CommentErrorTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Comment_lifecycle_branches()
    {
        await RegisterLoginAsync("comment-owner@example.com");
        Guid ownerId = await UserIdAsync("comment-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid todoId = await CreateTodoAsync(token, workspaceId);

        // Invalid mention (unknown user).
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/todos/{todoId}/comments", token, new { body = "hi", mentionedUserIds = new[] { Guid.CreateVersion7() } })).StatusCode);
        // Invalid body.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/todos/{todoId}/comments", token, new { body = "" })).StatusCode);

        using HttpResponseMessage created = await PostJsonAsync($"/api/v1/todos/{todoId}/comments", token, new { body = "first", mentionedUserIds = new[] { ownerId } });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Guid commentId = IdOf(created.Headers.Location!);

        using HttpResponseMessage list = await Client.GetAsync($"/api/v1/todos/{todoId}/comments");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync($"/api/v1/todos/{todoId}/comments/{commentId}", token, new { body = "edited" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PatchJsonAsync($"/api/v1/todos/{todoId}/comments/{Guid.CreateVersion7()}", token, new { body = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/todos/{todoId}/comments/{commentId}", token)).StatusCode);
    }

    private async Task<Guid> CreateWorkspaceAsync(string token)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Comment WS", description = (string?)null });
        return IdOf(response.Headers.Location!);
    }

    private async Task<Guid> CreateTodoAsync(string token, Guid workspaceId)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/todos", token, new { title = "Commented", description = (string?)null, priority = "Medium", workspaceId });
        return IdOf(response.Headers.Location!);
    }

    private async Task<Guid> UserIdAsync(string email)
    {
        await using var db = DbFixture.CreateContext();
        return await db.Users.AsNoTracking()
            .Where(user => user.Email == email)
            .Select(user => user.Id)
            .FirstAsync(TestContext.Current.CancellationToken);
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
}
