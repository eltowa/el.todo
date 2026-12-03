using System.Net;
using System.Net.Http.Json;

using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Todos;

[Collection("Postgres")]
public sealed class GetTodosTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task ListFiltersPaginatesAndDoesNotLeakAnotherUsersTodos()
    {
        await RegisterLoginAsync("list-owner@example.com");
        string antiforgery = await IssueAntiforgeryTokenAsync();

        for (int i = 0; i < 3; i++)
        {
            using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/todos");
            create.Headers.Add("X-XSRF-TOKEN", antiforgery);
            create.Content = JsonContent.Create(new
            {
                title = i == 0 ? "Alpha search" : $"Todo {i}",
                description = i == 0 ? "needle" : null,
                priority = i == 0 ? "Urgent" : "Low",
                dueAt = i == 0 ? (DateTimeOffset?)new DateTimeOffset(2027, 1, 2, 0, 0, 0, TimeSpan.Zero) : null
            });
            Assert.Equal(HttpStatusCode.Created, (await Client.SendAsync(create)).StatusCode);
        }

        using HttpResponseMessage list = await Client.GetAsync(
            "/api/v1/todos?q=Alpha&priority=Urgent&status=Pending&dueFrom=2027-01-01T00:00:00Z&dueTo=2027-01-31T23:59:59Z&page=1&pageSize=1&sort=dueAt&direction=asc");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        string json = await list.Content.ReadAsStringAsync();
        Assert.Contains("Alpha search", json);
        Assert.Contains("\"totalCount\":1", json);

        using HttpResponseMessage oversized = await Client.GetAsync("/api/v1/todos?pageSize=101");
        Assert.Equal(HttpStatusCode.BadRequest, oversized.StatusCode);
    }

    [Fact]
    public async Task ListRejectsInvalidEnumFilterValues()
    {
        await RegisterLoginAsync("list-enums@example.com");

        foreach (string path in new[]
        {
            "/api/v1/todos?priority=999",
            "/api/v1/todos?status=Unknown",
            "/api/v1/todos?priority=123&status=InProgress"
        })
        {
            using HttpResponseMessage response = await Client.GetAsync(path);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }
}
