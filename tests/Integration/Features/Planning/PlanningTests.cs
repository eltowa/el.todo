using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Planning;

[Collection("Postgres")]
[Trait("Category", "Planning")]
public sealed class PlanningTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Projects_milestones_cycles_relations_views_and_favorites_round_trip()
    {
        await RegisterLoginAsync("planning@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateWorkspaceAsync(token, "Planning Team");
        Guid workspaceId = IdOf(created.Headers.Location!);

        // Project lifecycle.
        using HttpResponseMessage projectResponse = await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/projects", token, new
        {
            name = "Roadmap",
            description = "The next quarter",
            status = "Started",
            targetDate = "2027-03-31",
            color = "#4F46E5"
        });
        Assert.Equal(HttpStatusCode.Created, projectResponse.StatusCode);
        Guid projectId = IdOf(projectResponse.Headers.Location!);

        using HttpResponseMessage projects = await Client.GetAsync($"/api/v1/workspaces/{workspaceId}/projects");
        Assert.Equal(HttpStatusCode.OK, projects.StatusCode);
        Assert.Contains("Roadmap", await projects.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        // Milestone.
        using HttpResponseMessage milestoneResponse = await PostJsonAsync(
            $"/api/v1/workspaces/{workspaceId}/projects/{projectId}/milestones", token,
            new { name = "Beta", description = (string?)null, targetDate = "2027-02-01", status = "Upcoming" });
        Assert.Equal(HttpStatusCode.Created, milestoneResponse.StatusCode);
        Guid milestoneId = IdOf(milestoneResponse.Headers.Location!);

        // Cycle.
        using HttpResponseMessage cycleResponse = await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/cycles", token,
            new { name = "Sprint 1", startsOn = "2026-12-01", endsOn = "2026-12-14" });
        Assert.Equal(HttpStatusCode.Created, cycleResponse.StatusCode);
        Guid cycleId = IdOf(cycleResponse.Headers.Location!);

        // Two todos.
        Guid firstTodo = await CreateTodoAsync(token, workspaceId, "First task");
        Guid secondTodo = await CreateTodoAsync(token, workspaceId, "Second task");

        // Plan the first todo.
        using HttpResponseMessage planned = await PatchJsonAsync($"/api/v1/todos/{firstTodo}/planning", token, new
        {
            projectId,
            milestoneId,
            cycleId,
            estimate = 5
        });
        Assert.Equal(HttpStatusCode.OK, planned.StatusCode);
        string plannedJson = await planned.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains($"\"projectId\":\"{projectId}\"", plannedJson);
        Assert.Contains("\"estimate\":5", plannedJson);

        // Relation.
        using HttpResponseMessage relationResponse = await PostJsonAsync($"/api/v1/todos/{firstTodo}/relations", token,
            new { targetTodoId = secondTodo, type = "Blocks" });
        Assert.Equal(HttpStatusCode.Created, relationResponse.StatusCode);
        Guid relationId = IdOf(relationResponse.Headers.Location!);

        using HttpResponseMessage relations = await Client.GetAsync($"/api/v1/todos/{firstTodo}/relations");
        Assert.Equal(HttpStatusCode.OK, relations.StatusCode);
        Assert.Contains("\"type\":\"Blocks\"", await relations.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        using HttpResponseMessage removeRelation = await DeleteAsync($"/api/v1/todos/{firstTodo}/relations/{relationId}", token);
        Assert.Equal(HttpStatusCode.NoContent, removeRelation.StatusCode);

        // Saved view.
        using HttpResponseMessage viewResponse = await PostJsonAsync("/api/v1/saved-views", token, new
        {
            name = "Open high priority",
            filter = new { status = "Pending", priority = "High" },
            workspaceId
        });
        Assert.Equal(HttpStatusCode.Created, viewResponse.StatusCode);
        Guid viewId = IdOf(viewResponse.Headers.Location!);

        using HttpResponseMessage views = await Client.GetAsync("/api/v1/saved-views");
        Assert.Equal(HttpStatusCode.OK, views.StatusCode);
        Assert.Contains("Open high priority", await views.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        using HttpResponseMessage deleteView = await DeleteAsync($"/api/v1/saved-views/{viewId}", token);
        Assert.Equal(HttpStatusCode.NoContent, deleteView.StatusCode);

        // Favorites.
        using HttpResponseMessage addFavorite = await PutAsync($"/api/v1/favorites/Project/{projectId}", token);
        Assert.Equal(HttpStatusCode.Created, addFavorite.StatusCode);

        using HttpResponseMessage favorites = await Client.GetAsync("/api/v1/favorites");
        Assert.Equal(HttpStatusCode.OK, favorites.StatusCode);
        Assert.Contains(projectId.ToString(), await favorites.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        using HttpResponseMessage removeFavorite = await DeleteAsync($"/api/v1/favorites/Project/{projectId}", token);
        Assert.Equal(HttpStatusCode.NoContent, removeFavorite.StatusCode);
    }

    private async Task<Guid> CreateTodoAsync(string token, Guid workspaceId, string title)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/todos", token, new
        {
            title,
            description = (string?)null,
            priority = "Medium",
            workspaceId
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return IdOf(response.Headers.Location!);
    }

    private async Task<HttpResponseMessage> CreateWorkspaceAsync(string token, string name)
    {
        using HttpRequestMessage request = Post("/api/v1/workspaces", token);
        request.Content = JsonContent.Create(new { name, description = (string?)null });
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body)
    {
        using HttpRequestMessage request = Post(path, token);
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

    private async Task<HttpResponseMessage> PutAsync(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> DeleteAsync(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return await Client.SendAsync(request);
    }

    private static HttpRequestMessage Post(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return request;
    }

    private static Guid IdOf(Uri location) =>
        Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);
}
