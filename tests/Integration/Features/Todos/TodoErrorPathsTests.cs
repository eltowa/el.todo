using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Todos;

/// <summary>Covers the validation, not-found and concurrency branches of the todo endpoints.</summary>
[Collection("Postgres")]
[Trait("Category", "Todos")]
public sealed class TodoErrorPathsTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Update_todo_error_paths()
    {
        await RegisterLoginAsync("todo-err-update@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid todoId = await CreateTodoAsync(token, "Editable");

        Guid missing = Guid.CreateVersion7();
        // Unknown todo.
        using HttpRequestMessage unknown = Patch($"/api/v1/todos/{missing}", token);
        unknown.Headers.IfMatch.ParseAdd("W/\"1\"");
        unknown.Content = JsonContent.Create(new { title = "x" });
        Assert.Equal(HttpStatusCode.NotFound, (await Client.SendAsync(unknown)).StatusCode);

        // Missing If-Match.
        using HttpRequestMessage noMatch = Patch($"/api/v1/todos/{todoId}", token);
        noMatch.Content = JsonContent.Create(new { title = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.SendAsync(noMatch)).StatusCode);

        // Wrong If-Match.
        using HttpRequestMessage wrong = Patch($"/api/v1/todos/{todoId}", token);
        wrong.Headers.IfMatch.ParseAdd("W/\"999999\"");
        wrong.Content = JsonContent.Create(new { title = "x" });
        Assert.Equal(HttpStatusCode.Conflict, (await Client.SendAsync(wrong)).StatusCode);

        string etag = await EtagAsync(todoId);

        // Invalid priority and completing through the patch endpoint.
        using HttpRequestMessage badPriority = Patch($"/api/v1/todos/{todoId}", token);
        badPriority.Headers.IfMatch.ParseAdd(etag);
        badPriority.Content = JsonContent.Create(new { priority = "Nonsense" });
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.SendAsync(badPriority)).StatusCode);

        using HttpRequestMessage complete = Patch($"/api/v1/todos/{todoId}", token);
        complete.Headers.IfMatch.ParseAdd(etag);
        complete.Content = JsonContent.Create(new { status = "Completed" });
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.SendAsync(complete)).StatusCode);

        // Immutable workspace.
        using HttpRequestMessage immutable = Patch($"/api/v1/todos/{todoId}", token);
        immutable.Headers.IfMatch.ParseAdd(etag);
        immutable.Content = JsonContent.Create(new { workspaceId = Guid.CreateVersion7() });
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.SendAsync(immutable)).StatusCode);
    }

    [Fact]
    public async Task Subtask_error_paths()
    {
        await RegisterLoginAsync("todo-err-sub@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid todoId = await CreateTodoAsync(token, "With subtasks");
        Guid missing = Guid.CreateVersion7();

        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync($"/api/v1/todos/{missing}/subtasks", token, new { title = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/todos/{todoId}/subtasks", token, new { title = "" })).StatusCode);

        using HttpResponseMessage created = await PostJsonAsync($"/api/v1/todos/{todoId}/subtasks", token, new { title = "step" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await PatchJsonAsync($"/api/v1/todos/{todoId}/subtasks/{missing}", token, new { title = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/todos/{todoId}/subtasks/{missing}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync($"/api/v1/todos/{todoId}/subtasks/order", token, new { ids = Array.Empty<Guid>() })).StatusCode);
    }

    [Fact]
    public async Task Comment_error_paths()
    {
        await RegisterLoginAsync("todo-err-comment@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid todoId = await CreateTodoAsync(token, "With comments", workspaceId);
        Guid missing = Guid.CreateVersion7();

        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync($"/api/v1/todos/{missing}/comments", token, new { body = "hi" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/todos/{todoId}/comments", token, new { body = "  " })).StatusCode);

        using HttpResponseMessage created = await PostJsonAsync($"/api/v1/todos/{todoId}/comments", token, new { body = "first" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await PatchJsonAsync($"/api/v1/todos/{todoId}/comments/{missing}", token, new { body = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync($"/api/v1/todos/{todoId}/comments/{missing}", token)).StatusCode);
    }

    [Fact]
    public async Task Bulk_error_paths()
    {
        await RegisterLoginAsync("todo-err-bulk@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid todoId = await CreateTodoAsync(token, "Bulk one");

        // No ids.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync("/api/v1/todos/bulk", token, new { ids = Array.Empty<Guid>(), patch = new { priority = "High" } })).StatusCode);
        // No patch.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync("/api/v1/todos/bulk", token, new { ids = new[] { todoId } })).StatusCode);
        // Invalid patch value.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync("/api/v1/todos/bulk", token, new { ids = new[] { todoId }, patch = new { priority = "Nope" } })).StatusCode);
        // Valid bulk update succeeds.
        using HttpResponseMessage ok = await PostJsonAsync("/api/v1/todos/bulk", token, new { ids = new[] { todoId }, patch = new { priority = "High" } });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
    }

    private async Task<Guid> CreateWorkspaceAsync(string token)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Err WS", description = (string?)null });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return IdOf(response.Headers.Location!);
    }

    private async Task<Guid> CreateTodoAsync(string token, string title, Guid? workspaceId = null)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/todos", token, new { title, description = (string?)null, priority = "Medium", workspaceId });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return IdOf(response.Headers.Location!);
    }

    private async Task<string> EtagAsync(Guid todoId)
    {
        using HttpResponseMessage response = await Client.GetAsync($"/api/v1/todos/{todoId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return response.Headers.ETag!.ToString();
    }

    private static HttpRequestMessage Patch(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return request;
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

    private async Task<HttpResponseMessage> PutJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path);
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
