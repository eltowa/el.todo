using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Todos;

/// <summary>Exercises the update/subtask/bulk mutation branches that happy-path tests skip.</summary>
[Collection("Postgres")]
[Trait("Category", "Todos")]
public sealed class TodoStateTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Update_todo_field_branches()
    {
        await RegisterLoginAsync("todo-state-update@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid todoId = await CreateTodoAsync(token, "Mutable");

        // Description + dueAt.
        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(todoId, token, new { description = "Now with detail", dueAt = DateTimeOffset.UtcNow.AddDays(1).ToString("O") })).StatusCode);
        // No-op update.
        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(todoId, token, new { title = "Mutable" })).StatusCode);

        // Category assign + clear.
        using HttpResponseMessage category = await PostJsonAsync("/api/v1/categories", token, new { name = "Cat", workspaceId = (Guid?)null, color = (string?)null });
        Guid categoryId = IdOf(category.Headers.Location!);
        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(todoId, token, new { categoryId })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(todoId, token, new { categoryId = (Guid?)null })).StatusCode);
        // Unknown category.
        Assert.Equal(HttpStatusCode.NotFound, (await PatchAsync(todoId, token, new { categoryId = Guid.CreateVersion7() })).StatusCode);

        // Completed todo cannot be patched.
        using HttpRequestMessage complete = new(HttpMethod.Post, $"/api/v1/todos/{todoId}/complete");
        complete.Headers.Add("X-XSRF-TOKEN", token);
        Assert.Equal(HttpStatusCode.OK, (await Client.SendAsync(complete)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PatchAsync(todoId, token, new { title = "Nope" })).StatusCode);
    }

    [Fact]
    public async Task Archived_todo_is_read_only()
    {
        await RegisterLoginAsync("todo-state-archive@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid todoId = await CreateTodoAsync(token, "Archive me");

        using HttpRequestMessage archive = new(HttpMethod.Post, $"/api/v1/todos/{todoId}/archive");
        archive.Headers.Add("X-XSRF-TOKEN", token);
        Assert.Equal(HttpStatusCode.OK, (await Client.SendAsync(archive)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PatchAsync(todoId, token, new { title = "Nope" })).StatusCode);
    }

    [Fact]
    public async Task Subtask_update_and_reorder()
    {
        await RegisterLoginAsync("todo-state-sub@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid todoId = await CreateTodoAsync(token, "Subtasks");

        using HttpResponseMessage first = await PostJsonAsync($"/api/v1/todos/{todoId}/subtasks", token, new { title = "one" });
        Guid firstId = IdOf(first.Headers.Location!);
        using HttpResponseMessage second = await PostJsonAsync($"/api/v1/todos/{todoId}/subtasks", token, new { title = "two" });
        Guid secondId = IdOf(second.Headers.Location!);

        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync($"/api/v1/todos/{todoId}/subtasks/{firstId}", token, new { title = "renamed", isCompleted = true })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PutJsonAsync($"/api/v1/todos/{todoId}/subtasks/order", token, new { ids = new[] { secondId, firstId } })).StatusCode);
    }

    [Fact]
    public async Task Bulk_patch_branches()
    {
        await RegisterLoginAsync("todo-state-bulk@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid todoId = await CreateTodoAsync(token, "Bulk");

        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync("/api/v1/todos/bulk", token, new { ids = new[] { todoId }, patch = new { status = "InProgress" } })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync("/api/v1/todos/bulk", token, new { ids = new[] { todoId }, patch = new { dueAt = DateTimeOffset.UtcNow.AddDays(3).ToString("O") } })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync("/api/v1/todos/bulk", token, new { ids = new[] { todoId }, patch = new { priority = "Urgent" } })).StatusCode);
    }

    private async Task<Guid> CreateTodoAsync(string token, string title)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/todos", token, new { title, description = (string?)null, priority = "Medium" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return IdOf(response.Headers.Location!);
    }

    private async Task<HttpResponseMessage> PatchAsync(Guid todoId, string token, object body)
    {
        string etag = await EtagAsync(todoId);
        var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/todos/{todoId}");
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Headers.IfMatch.ParseAdd(etag);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task<string> EtagAsync(Guid todoId)
    {
        using HttpResponseMessage response = await Client.GetAsync($"/api/v1/todos/{todoId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return response.Headers.ETag!.ToString();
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

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);
}
