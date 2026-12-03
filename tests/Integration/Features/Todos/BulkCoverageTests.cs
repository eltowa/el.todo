using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Todos;

/// <summary>Covers bulk update scope, archive, status and field-change branches.</summary>
[Collection("Postgres")]
[Trait("Category", "Todos")]
public sealed class BulkCoverageTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Mixed_scopes_invalid_status_and_archived_are_rejected()
    {
        await RegisterLoginAsync("bulk-cov-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        Guid personal = await CreateTodoAsync(token, "Personal");
        Guid workspaceId = IdOf((await PostJsonAsync(
            "/api/v1/workspaces", token, new { name = "Bulk WS", description = (string?)null })).Headers.Location!);
        Guid workspaceTodo = await CreateTodoAsync(token, "Workspace", workspaceId);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync("/api/v1/todos/bulk", token, new
        {
            ids = new[] { personal, workspaceTodo },
            patch = new { priority = "High" },
        })).StatusCode);

        Guid secondWorkspace = IdOf((await PostJsonAsync(
            "/api/v1/workspaces", token, new { name = "Bulk WS 2", description = (string?)null })).Headers.Location!);
        Guid otherWorkspaceTodo = await CreateTodoAsync(token, "Other workspace", secondWorkspace);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync("/api/v1/todos/bulk", token, new
        {
            ids = new[] { workspaceTodo, otherWorkspaceTodo },
            patch = new { priority = "High" },
        })).StatusCode);

        // Completing through bulk is rejected.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync("/api/v1/todos/bulk", token, new
        {
            ids = new[] { personal },
            patch = new { status = "Completed" },
        })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync("/api/v1/todos/bulk", token, new
        {
            ids = new[] { personal },
            patch = new { priority = "Nope" },
        })).StatusCode);

        // An archived todo blocks the whole batch.
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(
            $"/api/v1/todos/{personal}/archive", token, new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync("/api/v1/todos/bulk", token, new
        {
            ids = new[] { personal },
            patch = new { priority = "High" },
        })).StatusCode);
    }

    [Fact]
    public async Task Due_date_category_and_noop_branches()
    {
        await RegisterLoginAsync("bulk-cov-fields@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        Guid categoryId = IdOf((await PostJsonAsync(
            "/api/v1/categories", token, new { name = "Bulk cat", workspaceId = (Guid?)null, color = (string?)null })).Headers.Location!);
        Guid active = await CreateTodoAsync(token, "Active");
        Guid completed = await CreateTodoAsync(token, "Completed");
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(
            $"/api/v1/todos/{completed}/complete", token, new { })).StatusCode);

        DateTimeOffset due = Factory.TimeProvider.UtcNow.AddDays(7);
        using HttpResponseMessage assigned = await PostJsonAsync("/api/v1/todos/bulk", token, new
        {
            ids = new[] { active, completed },
            patch = new { dueAt = due, categoryId },
        });
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        var body = await assigned.Content.ReadFromJsonAsync<BulkResponse>();
        Assert.Equal(1, body!.Updated);
        Assert.Equal(1, body.Skipped);

        // Clearing the category and re-setting the same priority.
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync("/api/v1/todos/bulk", token, new
        {
            ids = new[] { active },
            patch = new { categoryId = (Guid?)null },
        })).StatusCode);

        using HttpResponseMessage noop = await PostJsonAsync("/api/v1/todos/bulk", token, new
        {
            ids = new[] { active },
            patch = new { priority = "Medium" },
        });
        Assert.Equal(HttpStatusCode.OK, noop.StatusCode);
        var noopBody = await noop.Content.ReadFromJsonAsync<BulkResponse>();
        Assert.Equal(0, noopBody!.Updated);
        Assert.Equal(1, noopBody.Skipped);
    }

    private async Task<Guid> CreateTodoAsync(string token, string title, Guid? workspaceId = null)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/todos", token, new
        {
            title,
            description = (string?)null,
            priority = "Medium",
            workspaceId,
        });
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

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record BulkResponse(int Updated, int Skipped);
}
