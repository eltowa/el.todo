using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Organization;

/// <summary>Second batch of organization branches: scope, validation, update and todo-tag assignment.</summary>
[Collection("Postgres")]
[Trait("Category", "Organization")]
public sealed class OrganizationScopeTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Category_update_and_scope_branches()
    {
        await RegisterLoginAsync("org2-cat@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        // Invalid colour and update no-op.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync("/api/v1/categories", token, new { name = "Bad", workspaceId = (Guid?)null, color = "red" })).StatusCode);

        using HttpResponseMessage created = await PostJsonAsync("/api/v1/categories", token, new { name = "Work", workspaceId = (Guid?)null, color = "#112233" });
        Guid categoryId = IdOf(created.Headers.Location!);

        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync($"/api/v1/categories/{categoryId}", token, new { name = "Work", color = "#112233" }, await CategoryEtagAsync(categoryId))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PatchJsonAsync($"/api/v1/categories/{categoryId}", token, new { name = "", color = (string?)null }, await CategoryEtagAsync(categoryId))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PatchJsonAsync($"/api/v1/categories/{categoryId}", token, new { name = "Work", color = "blue" }, await CategoryEtagAsync(categoryId))).StatusCode);

        using HttpResponseMessage personalList = await Client.GetAsync("/api/v1/categories");
        Assert.Equal(HttpStatusCode.OK, personalList.StatusCode);

        // Workspace scope.
        using HttpResponseMessage workspace = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Org WS", description = (string?)null });
        Guid workspaceId = IdOf(workspace.Headers.Location!);
        using HttpResponseMessage workspaceCategory = await PostJsonAsync("/api/v1/categories", token, new { name = "Team Cat", workspaceId, color = (string?)null });
        Assert.Equal(HttpStatusCode.Created, workspaceCategory.StatusCode);

        using HttpResponseMessage workspaceList = await Client.GetAsync($"/api/v1/categories?workspaceId={workspaceId}");
        Assert.Equal(HttpStatusCode.OK, workspaceList.StatusCode);
    }

    [Fact]
    public async Task Tag_update_branches()
    {
        await RegisterLoginAsync("org2-tag@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        using HttpResponseMessage created = await PostJsonAsync("/api/v1/tags", token, new { name = "Urgent", workspaceId = (Guid?)null, color = (string?)null });
        Guid tagId = IdOf(created.Headers.Location!);

        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync($"/api/v1/tags/{tagId}", token, new { name = "Urgent", color = (string?)null }, await TagEtagAsync(tagId))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PatchJsonAsync($"/api/v1/tags/{tagId}", token, new { name = "", color = (string?)null }, await TagEtagAsync(tagId))).StatusCode);
    }

    [Fact]
    public async Task Todo_tag_assignment_branches()
    {
        await RegisterLoginAsync("org2-todotag@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid todoId = await CreateTodoAsync(token, workspaceId);

        using HttpResponseMessage tag = await PostJsonAsync("/api/v1/tags", token, new { name = "Team tag", workspaceId, color = (string?)null });
        Guid tagId = IdOf(tag.Headers.Location!);

        Assert.Equal(HttpStatusCode.NoContent, (await PutAsync($"/api/v1/todos/{todoId}/tags/{tagId}", token)).StatusCode);
        // Assigning again is idempotent.
        Assert.Equal(HttpStatusCode.NoContent, (await PutAsync($"/api/v1/todos/{todoId}/tags/{tagId}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/todos/{todoId}/tags/{tagId}", token)).StatusCode);

        // A personal tag cannot be assigned to a workspace todo.
        using HttpResponseMessage personalTag = await PostJsonAsync("/api/v1/tags", token, new { name = "Personal tag", workspaceId = (Guid?)null, color = (string?)null });
        Guid personalTagId = IdOf(personalTag.Headers.Location!);
        Assert.True((await PutAsync($"/api/v1/todos/{todoId}/tags/{personalTagId}", token)).StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Conflict);
    }

    private async Task<Guid> CreateWorkspaceAsync(string token)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Org2 WS", description = (string?)null });
        return IdOf(response.Headers.Location!);
    }

    private async Task<Guid> CreateTodoAsync(string token, Guid workspaceId)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/todos", token, new { title = "Org task", description = (string?)null, priority = "Medium", workspaceId });
        return IdOf(response.Headers.Location!);
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PatchJsonAsync(string path, string token, object body, string? ifMatch = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        if (ifMatch is not null) request.Headers.IfMatch.ParseAdd(ifMatch);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task<string> CategoryEtagAsync(Guid id)
    {
        using HttpResponseMessage response = await Client.GetAsync("/api/v1/categories");
        var page = await response.Content.ReadFromJsonAsync<OrgPage>();
        return $"W/\"{page!.Items.First(item => item.Id == id).Version}\"";
    }

    private async Task<string> TagEtagAsync(Guid id)
    {
        using HttpResponseMessage response = await Client.GetAsync("/api/v1/tags");
        var page = await response.Content.ReadFromJsonAsync<OrgPage>();
        return $"W/\"{page!.Items.First(item => item.Id == id).Version}\"";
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

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record OrgPage(List<OrgItem> Items);
    private sealed record OrgItem(Guid Id, uint Version);
}
