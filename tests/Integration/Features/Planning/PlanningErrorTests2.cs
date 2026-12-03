using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Planning;

/// <summary>Second batch of planning error branches: milestones, cycles, relations, todo planning.</summary>
[Collection("Postgres")]
[Trait("Category", "Planning")]
public sealed class PlanningErrorTests2(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Milestone_error_paths()
    {
        await RegisterLoginAsync("plan2-ms@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid projectId = await CreateProjectAsync(token, workspaceId);
        Guid missing = Guid.CreateVersion7();

        // Unknown project.
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/projects/{missing}/milestones", token, new { name = "m" })).StatusCode);
        // Invalid status.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/projects/{projectId}/milestones", token, new { name = "m", status = "Nope" })).StatusCode);
        // Invalid name.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/projects/{projectId}/milestones", token, new { name = "" })).StatusCode);

        using HttpResponseMessage created = await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/projects/{projectId}/milestones", token, new { name = "Beta", targetDate = "2027-02-01", status = "Upcoming" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Guid milestoneId = IdOf(created.Headers.Location!);

        using HttpResponseMessage list = await Client.GetAsync($"/api/v1/workspaces/{workspaceId}/projects/{projectId}/milestones");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await PatchJsonAsync($"/api/v1/workspaces/{workspaceId}/projects/{projectId}/milestones/{missing}", token, new { name = "x", status = "Upcoming" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync($"/api/v1/workspaces/{workspaceId}/projects/{projectId}/milestones/{missing}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync($"/api/v1/workspaces/{workspaceId}/projects/{projectId}/milestones/{milestoneId}", token, new { name = "GA", status = "Completed" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/workspaces/{workspaceId}/projects/{projectId}/milestones/{milestoneId}", token)).StatusCode);
    }

    [Fact]
    public async Task Cycle_error_paths()
    {
        await RegisterLoginAsync("plan2-cy@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid missing = Guid.CreateVersion7();

        using HttpResponseMessage created = await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/cycles", token, new { name = "Sprint", startsOn = "2026-12-01", endsOn = "2026-12-14" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Guid cycleId = IdOf(created.Headers.Location!);

        using HttpResponseMessage list = await Client.GetAsync($"/api/v1/workspaces/{workspaceId}/cycles");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await PatchJsonAsync($"/api/v1/workspaces/{workspaceId}/cycles/{missing}", token, new { name = "x", startsOn = "2026-12-01", endsOn = "2026-12-02" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PatchJsonAsync($"/api/v1/workspaces/{workspaceId}/cycles/{cycleId}", token, new { name = "x", startsOn = "2026-12-14", endsOn = "2026-12-01" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync($"/api/v1/workspaces/{workspaceId}/cycles/{cycleId}", token, new { name = "Sprint 2", startsOn = "2026-12-01", endsOn = "2026-12-21" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/workspaces/{workspaceId}/cycles/{cycleId}", token)).StatusCode);
    }

    [Fact]
    public async Task Todo_planning_error_paths()
    {
        await RegisterLoginAsync("plan2-tp@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid projectId = await CreateProjectAsync(token, workspaceId);
        Guid todoId = await CreateTodoAsync(token, workspaceId);

        using HttpResponseMessage milestoneResponse = await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/projects/{projectId}/milestones", token, new { name = "M", status = "Upcoming" });
        Guid milestoneId = IdOf(milestoneResponse.Headers.Location!);

        // Valid planning assignment.
        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync($"/api/v1/todos/{todoId}/planning", token, new { projectId, milestoneId, estimate = 3 })).StatusCode);
        // Unknown milestone.
        Assert.Equal(HttpStatusCode.NotFound, (await PatchJsonAsync($"/api/v1/todos/{todoId}/planning", token, new { milestoneId = Guid.CreateVersion7() })).StatusCode);
        // Estimate out of range.
        Assert.Equal(HttpStatusCode.BadRequest, (await PatchJsonAsync($"/api/v1/todos/{todoId}/planning", token, new { estimate = -1 })).StatusCode);
        // Clearing the project clears the milestone.
        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync($"/api/v1/todos/{todoId}/planning", token, new { projectId = (Guid?)null })).StatusCode);
    }

    private async Task<Guid> CreateWorkspaceAsync(string token)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Plan2 WS", description = (string?)null });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return IdOf(response.Headers.Location!);
    }

    private async Task<Guid> CreateProjectAsync(string token, Guid workspaceId)
    {
        using HttpResponseMessage response = await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/projects", token, new { name = "Project" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return IdOf(response.Headers.Location!);
    }

    private async Task<Guid> CreateTodoAsync(string token, Guid workspaceId)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/todos", token, new { title = "Plan task", description = (string?)null, priority = "Medium", workspaceId });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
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
