using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Todos;

/// <summary>Second batch of todo-adjacent branches: subtasks, bulk, archive and notifications.</summary>
[Collection("Postgres")]
[Trait("Category", "Todos")]
public sealed class TodoErrorPathsTests2(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Subtask_personal_and_reorder_branches()
    {
        await RegisterLoginAsync("todo2-sub@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid todoId = await CreateTodoAsync(token, null);

        using HttpResponseMessage first = await PostJsonAsync($"/api/v1/todos/{todoId}/subtasks", token, new { title = "one" });
        Guid firstId = IdOf(first.Headers.Location!);

        // No-op update.
        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync($"/api/v1/todos/{todoId}/subtasks/{firstId}", token, new { title = "one" })).StatusCode);
        // Reorder with unknown ids.
        Assert.True((await PutJsonAsync($"/api/v1/todos/{todoId}/subtasks/order", token, new { ids = new[] { Guid.CreateVersion7() } })).StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Bulk_category_and_status_branches()
    {
        await RegisterLoginAsync("todo2-bulk@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid todoId = await CreateTodoAsync(token, null);

        using HttpResponseMessage category = await PostJsonAsync("/api/v1/categories", token, new { name = "Bulk cat", workspaceId = (Guid?)null, color = (string?)null });
        Guid categoryId = IdOf(category.Headers.Location!);

        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync("/api/v1/todos/bulk", token, new { ids = new[] { todoId }, patch = new { categoryId } })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync("/api/v1/todos/bulk", token, new { ids = new[] { todoId }, patch = new { status = "InProgress", priority = "Low" } })).StatusCode);
    }

    [Fact]
    public async Task Notification_list_and_preferences()
    {
        await RegisterLoginAsync("todo2-notif@example.com");

        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/v1/notifications?unreadOnly=true&page=1&pageSize=10")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/v1/notifications/unread-count")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/v1/notifications/preferences")).StatusCode);

        // Marking an unknown notification read is a 404.
        using HttpRequestMessage read = new(HttpMethod.Post, $"/api/v1/notifications/{Guid.CreateVersion7()}/read");
        read.Headers.Add("X-XSRF-TOKEN", await IssueAntiforgeryTokenAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await Client.SendAsync(read)).StatusCode);
    }

    private async Task<Guid> CreateTodoAsync(string token, Guid? workspaceId)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/todos", token, new { title = "Todo2", description = (string?)null, priority = "Medium", workspaceId });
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

    private async Task<HttpResponseMessage> PutJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);
}
