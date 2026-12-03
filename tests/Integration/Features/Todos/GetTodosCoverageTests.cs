using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Todos;

/// <summary>Covers todo list validation, filters and every sort/direction combination.</summary>
[Collection("Postgres")]
[Trait("Category", "Todos")]
public sealed class GetTodosCoverageTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Paging_direction_and_search_validation()
    {
        await RegisterLoginAsync("gettodos-cov@example.com");
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.GetAsync("/api/v1/todos?page=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.GetAsync("/api/v1/todos?pageSize=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.GetAsync("/api/v1/todos?pageSize=101")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.GetAsync("/api/v1/todos?direction=up")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.GetAsync($"/api/v1/todos?q={new string('a', 101)}")).StatusCode);
    }

    [Fact]
    public async Task Filters_and_sort_directions()
    {
        await RegisterLoginAsync("gettodos-filters@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        Guid categoryId = IdOf((await PostJsonAsync(
            "/api/v1/categories", token, new { name = "Filter cat", workspaceId = (Guid?)null, color = (string?)null })).Headers.Location!);
        Guid tagId = IdOf((await PostJsonAsync(
            "/api/v1/tags", token, new { name = "Filter tag", workspaceId = (Guid?)null, color = (string?)null })).Headers.Location!);

        DateTimeOffset due = Factory.TimeProvider.UtcNow.AddDays(3);
        Guid first = IdOf((await PostJsonAsync("/api/v1/todos", token, new
        {
            title = "Alpha",
            description = (string?)null,
            priority = "High",
            dueAt = due,
            categoryId,
        })).Headers.Location!);
        _ = IdOf((await PostJsonAsync("/api/v1/todos", token, new
        {
            title = "Beta",
            description = "second",
            priority = "Low",
        })).Headers.Location!);
        Assert.Equal(HttpStatusCode.NoContent, (await PutAsync($"/api/v1/todos/{first}/tags/{tagId}", token)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/api/v1/todos?due={Uri.EscapeDataString(due.ToString("O"))}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/api/v1/todos?categoryId={categoryId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/api/v1/todos?tagId={tagId}&tagMode=all")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/api/v1/todos?tagId={tagId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/v1/todos?overdue=true")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/v1/todos?assignedToMe=true")).StatusCode);

        foreach (string sort in new[] { "dueAt", "createdAt", "updatedAt", "priority", "title", "status" })
        {
            Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/api/v1/todos?sort={sort}&direction=asc")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/api/v1/todos?sort={sort}&direction=desc")).StatusCode);
        }
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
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

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);
}
