using System.Net;
using System.Net.Http.Json;

using Api.Domain.Todos;

using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Todos;

[Collection("Postgres")]
[Trait("Category", "TodoLifecycle")]
public sealed class ReopenTodoTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task ReopenChangesCompletedToPendingAndIsIdempotent()
    {
        await RegisterLoginAsync("reopen-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Uri location = await CreateTodoAsync(token);

        string basePath = location.ToString().TrimEnd('/');
        using HttpResponseMessage completed = await Client.SendAsync(Post(basePath + "/complete", token));
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);

        using HttpResponseMessage reopened = await Client.SendAsync(Post(basePath + "/reopen", token));
        Assert.Equal(HttpStatusCode.OK, reopened.StatusCode);
        var response = await reopened.Content.ReadFromJsonAsync<Response>();
        Assert.Equal("Pending", response!.Status);
        Assert.Null(response.CompletedAt);

        using HttpResponseMessage repeated = await Client.SendAsync(Post(basePath + "/reopen", token));
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        var repeatedResponse = await repeated.Content.ReadFromJsonAsync<Response>();
        Assert.Equal("Pending", repeatedResponse!.Status);
    }

    [Fact]
    public async Task ReopenPendingIsSuccessfulAndCrossUserAccessIsHidden()
    {
        await RegisterLoginAsync("reopen-pending@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Uri location = await CreateTodoAsync(token);

        using HttpResponseMessage pending = await Client.SendAsync(Post(location.ToString().TrimEnd('/') + "/reopen", token));
        Assert.Equal(HttpStatusCode.OK, pending.StatusCode);

        await RegisterLoginAsync("reopen-other@example.com");
        string otherToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage hidden = await Client.SendAsync(Post(location.ToString().TrimEnd('/') + "/reopen", otherToken));
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
    }

    [Fact]
    public async Task ReopenDoesNotRequireAntiforgery()
    {
        await RegisterLoginAsync("reopen-no-csrf@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Uri location = await CreateTodoAsync(token);
        using HttpRequestMessage request = new(HttpMethod.Post, location.ToString().TrimEnd('/') + "/reopen");
        using HttpResponseMessage response = await Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<Uri> CreateTodoAsync(string token)
    {
        using HttpRequestMessage request = Post("/api/v1/todos", token);
        request.Content = JsonContent.Create(new { title = "Reopen me", priority = "Medium" });
        using HttpResponseMessage response = await Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return response.Headers.Location!;
    }

    private HttpRequestMessage Post(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return request;
    }

    private sealed record Response(string Status, DateTimeOffset? CompletedAt);
}
