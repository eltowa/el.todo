using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Todos;

/// <summary>Covers the todo list filter validation and creation branches.</summary>
[Collection("Postgres")]
[Trait("Category", "Todos")]
public sealed class TodoQueryErrorTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task List_filter_validation_and_paths()
    {
        await RegisterLoginAsync("query-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        await CreateTodoAsync(token, workspaceId, "Alpha");
        await CreateTodoAsync(token, workspaceId, "Beta");

        Assert.Equal(HttpStatusCode.BadRequest, (await Client.GetAsync("/api/v1/todos?sort=nonsense")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.GetAsync("/api/v1/todos?scope=everywhere")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.GetAsync("/api/v1/todos?state=purged")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.GetAsync("/api/v1/todos?priority=Nope")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.GetAsync("/api/v1/todos?status=Nope")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/v1/todos?q=Alpha&sort=title&direction=desc")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/api/v1/todos?scope=workspace&workspaceId={workspaceId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/api/v1/todos?workspaceId={workspaceId}&priority=Medium&status=Pending")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/v1/todos?state=archived")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/v1/todos?state=deleted")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/v1/todos?scope=personal")).StatusCode);
    }

    [Fact]
    public async Task Create_todo_validation_and_scope()
    {
        await RegisterLoginAsync("create-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync("/api/v1/todos", token, new { title = "", priority = "Medium" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync("/api/v1/todos", token, new { title = "t", priority = "Nope" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync("/api/v1/todos", token, new { title = "t", priority = "Medium", categoryId = Guid.CreateVersion7() })).StatusCode);

        // A workspace category cannot be attached to a personal todo.
        using HttpResponseMessage category = await PostJsonAsync("/api/v1/categories", token, new { name = "Team", workspaceId, color = (string?)null });
        Guid categoryId = IdOf(category.Headers.Location!);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync("/api/v1/todos", token, new { title = "t", priority = "Medium", categoryId })).StatusCode);

        // Unknown workspace.
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync("/api/v1/todos", token, new { title = "t", priority = "Medium", workspaceId = Guid.CreateVersion7() })).StatusCode);
    }

    private async Task<Guid> CreateWorkspaceAsync(string token)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Query WS", description = (string?)null });
        return IdOf(response.Headers.Location!);
    }

    private async Task CreateTodoAsync(string token, Guid workspaceId, string title)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/todos", token, new { title, description = (string?)null, priority = "Medium", workspaceId });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);
}
