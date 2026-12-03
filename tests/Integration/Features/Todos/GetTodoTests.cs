using System.Net;
using System.Net.Http.Json;

using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Todos;

[Collection("Postgres")]
public sealed class GetTodoTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task DetailReturnsETagAndAnotherUsersTodoIsHidden()
    {
        await RegisterLoginAsync("detail-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/todos");
        create.Headers.Add("X-XSRF-TOKEN", ownerToken);
        create.Content = JsonContent.Create(new { title = "Owner todo", priority = "Medium" });
        using HttpResponseMessage created = await Client.SendAsync(create);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var location = created.Headers.Location;
        Assert.NotNull(location);

        using HttpResponseMessage detail = await Client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        Assert.True(detail.Headers.ETag is not null);

        await RegisterLoginAsync("detail-other@example.com");
        using HttpResponseMessage hidden = await Client.GetAsync(location);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        var problem = await hidden.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.NotNull(problem);
        Assert.Equal("not_found", problem!.Code);
        Assert.False(string.IsNullOrWhiteSpace(problem.CorrelationId));
    }

    private sealed record ProblemResponse(string Code, string CorrelationId);
}
