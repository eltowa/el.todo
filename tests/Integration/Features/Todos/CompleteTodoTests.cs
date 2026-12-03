using System.Net;
using System.Net.Http.Json;

using Api.Domain.Todos;

using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Todos;

[Collection("Postgres")]
[Trait("Category", "TodoLifecycle")]
public sealed class CompleteTodoTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task CompleteIsIdempotentAndHidesAnotherUsersTodo()
    {
        Guid ownerId = await RegisterLoginAsync("complete-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Uri location = await CreateTodoAsync(token, "Complete me");
        Guid id = Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

        using HttpRequestMessage complete1 = Post(location.ToString().TrimEnd('/') + "/complete", token);
        using HttpResponseMessage first = await Client.SendAsync(complete1);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var completed = await first.Content.ReadFromJsonAsync<TodoLifecycleResponse>();
        Assert.Equal("Completed", completed!.Status);
        Assert.Equal(ownerId, completed.CompletedByUserId);

        using HttpRequestMessage complete2 = Post(location.ToString().TrimEnd('/') + "/complete", token);
        using HttpResponseMessage second = await Client.SendAsync(complete2);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var repeated = await second.Content.ReadFromJsonAsync<TodoLifecycleResponse>();
        Assert.Equal("Completed", repeated!.Status);

        await using (var db = DbFixture.CreateContext())
        {
            TodoItem? todo = await db.TodoItems.FindAsync(id);
            Assert.NotNull(todo);
            Assert.Equal(TodoStatus.Completed, todo.Status);
        }

        await RegisterLoginAsync("complete-other@example.com");
        string otherToken = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage hidden = Post(location.ToString().TrimEnd('/') + "/complete", otherToken);
        using HttpResponseMessage hiddenResponse = await Client.SendAsync(hidden);
        Assert.Equal(HttpStatusCode.NotFound, hiddenResponse.StatusCode);
    }

    [Fact]
    public async Task CompleteRequiresAuthenticationAndAntiforgery()
    {
        await RegisterLoginAsync("complete-security@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Uri location = await CreateTodoAsync(token, "Security");

        using HttpRequestMessage missing = new(HttpMethod.Post, location.ToString().TrimEnd('/') + "/complete");
        using HttpResponseMessage missingResponse = await Client.SendAsync(missing);
        Assert.Equal(HttpStatusCode.BadRequest, missingResponse.StatusCode);
    }

    private async Task<Uri> CreateTodoAsync(string token, string title)
    {
        using HttpRequestMessage request = Post("/api/v1/todos", token);
        request.Content = JsonContent.Create(new { title, priority = "Low" });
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

    private sealed record TodoLifecycleResponse(string Status, Guid? CompletedByUserId);
}
