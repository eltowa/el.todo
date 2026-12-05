using System.Net;
using System.Net.Http.Json;

using Api.Domain.Todos;

using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Todos;

[Collection("Postgres")]
[Trait("Category", "TodoLifecycle")]
public sealed class DeleteRestoreTodoTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task DeleteIsIdempotentAndRestoreAtBoundarySucceeds()
    {
        await RegisterLoginAsync("delete-boundary@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Uri location = await CreateTodoAsync(token);
        Guid id = Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

        using HttpRequestMessage delete1 = new(HttpMethod.Delete, location);
        delete1.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage first = await Client.SendAsync(delete1);
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);

        using HttpRequestMessage delete2 = new(HttpMethod.Delete, location);
        delete2.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage second = await Client.SendAsync(delete2);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);

        await using (var db = DbFixture.CreateContext())
        {
            TodoItem todo = await db.TodoItems.IgnoreQueryFilters().SingleAsync(x => x.Id == id);
            Assert.NotNull(todo.DeletedAt);
        }

        Factory.TimeProvider.UtcNow = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
        await LoginAsync("delete-boundary@example.com");
        string boundaryToken = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage restore = Post(location.ToString().TrimEnd('/') + "/restore", boundaryToken);
        using HttpResponseMessage restored = await Client.SendAsync(restore);
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        var body = await restored.Content.ReadFromJsonAsync<Response>(TestContext.Current.CancellationToken);
        Assert.Equal("Pending", body!.Status);

        await using (var db = DbFixture.CreateContext())
        {
            TodoItem todo = await db.TodoItems.SingleAsync(x => x.Id == id);
            Assert.Null(todo.DeletedAt);
        }
    }

    [Fact]
    public async Task RestoreOneTickAfterThirtyDaysReturnsGone()
    {
        await RegisterLoginAsync("delete-expired@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Uri location = await CreateTodoAsync(token);

        using HttpRequestMessage delete = new(HttpMethod.Delete, location);
        delete.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage deleted = await Client.SendAsync(delete, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        Factory.TimeProvider.UtcNow = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero).AddTicks(1);
        await LoginAsync("delete-expired@example.com");
        string expiredToken = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage restore = Post(location.ToString().TrimEnd('/') + "/restore", expiredToken);
        using HttpResponseMessage response = await Client.SendAsync(restore, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("retention_expired", problem!.Code);
        Assert.False(string.IsNullOrWhiteSpace(problem.CorrelationId));
    }

    [Fact]
    public async Task RestoreWithoutDeleteReturnsConflictAndAnotherUserIsHidden()
    {
        await RegisterLoginAsync("restore-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Uri location = await CreateTodoAsync(token);

        using HttpResponseMessage conflict = await Client.SendAsync(Post(location.ToString().TrimEnd('/') + "/restore", token), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        await RegisterLoginAsync("restore-other@example.com");
        string otherToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage hidden = await Client.SendAsync(Post(location.ToString().TrimEnd('/') + "/restore", otherToken), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
    }

    [Fact]
    public async Task DeleteDoesNotRequireAntiforgery()
    {
        await RegisterLoginAsync("delete-no-csrf@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Uri location = await CreateTodoAsync(token);
        using HttpRequestMessage request = new(HttpMethod.Delete, location);
        using HttpResponseMessage response = await Client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private async Task<Uri> CreateTodoAsync(string token)
    {
        using HttpRequestMessage request = Post("/api/v1/todos", token);
        request.Content = JsonContent.Create(new { title = "Delete me", priority = "Low" });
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

    private sealed record Response(string Status);
    private sealed record Problem(string Code, string CorrelationId);
}
