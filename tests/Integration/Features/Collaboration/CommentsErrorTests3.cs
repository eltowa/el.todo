using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Collaboration;

/// <summary>Covers comment scope/archive/no-change branches.</summary>
[Collection("Postgres")]
[Trait("Category", "Collaboration")]
public sealed class CommentsErrorTests3(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Comment_scope_and_archive_branches()
    {
        await RegisterLoginAsync("cmt3@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        // Personal todos cannot be commented on.
        Guid personal = await CreateTodoAsync(token, null);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/todos/{personal}/comments", token, new { body = "hi" })).StatusCode);

        // Archived workspace todos reject comments.
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid workspaceTodo = await CreateTodoAsync(token, workspaceId);
        using HttpRequestMessage archive = new(HttpMethod.Post, $"/api/v1/todos/{workspaceTodo}/archive");
        archive.Headers.Add("X-XSRF-TOKEN", token);
        Assert.Equal(HttpStatusCode.OK, (await Client.SendAsync(archive)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync($"/api/v1/todos/{workspaceTodo}/comments", token, new { body = "hi" })).StatusCode);
    }

    [Fact]
    public async Task Comment_edit_no_change_and_delete_idempotency()
    {
        await RegisterLoginAsync("cmt3-edit@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid todoId = await CreateTodoAsync(token, workspaceId);

        using HttpResponseMessage created = await PostJsonAsync($"/api/v1/todos/{todoId}/comments", token, new { body = "stable" });
        Guid commentId = IdOf(created.Headers.Location!);

        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync($"/api/v1/todos/{todoId}/comments/{commentId}", token, new { body = "stable" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/todos/{todoId}/comments/{commentId}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/todos/{todoId}/comments/{commentId}", token)).StatusCode);
    }

    private async Task<Guid> CreateWorkspaceAsync(string token)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Cmt3 WS", description = (string?)null });
        return IdOf(response.Headers.Location!);
    }

    private async Task<Guid> CreateTodoAsync(string token, Guid? workspaceId)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/todos", token, new { title = "Cmt3", description = (string?)null, priority = "Medium", workspaceId });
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

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);
}
