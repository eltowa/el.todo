using System.Net;
using System.Net.Http.Json;

using Api.Domain.Todos;
using Api.Infrastructure.Persistence;

using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Todos;

[Collection("Postgres")]
[Trait("Category", "TodoRemainder")]
public sealed class TodoRemainderTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Archive_and_unarchive_are_idempotent_and_block_mutations()
    {
        await RegisterLoginAsync("remainder-archive@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateTodoAsync(token, "Archive me");
        Uri location = created.Headers.Location!;

        using HttpResponseMessage archived = await Client.SendAsync(Post($"{location}/archive", token));
        Assert.Equal(HttpStatusCode.OK, archived.StatusCode);
        using HttpResponseMessage archivedAgain = await Client.SendAsync(Post($"{location}/archive", token));
        Assert.Equal(HttpStatusCode.OK, archivedAgain.StatusCode);

        using HttpResponseMessage detail = await Client.GetAsync(location);
        string etag = detail.Headers.ETag!.ToString();
        using HttpRequestMessage update = new(HttpMethod.Patch, location);
        update.Headers.Add("X-XSRF-TOKEN", token);
        update.Headers.IfMatch.ParseAdd(etag);
        update.Content = JsonContent.Create(new { title = "Nope" });
        using HttpResponseMessage blocked = await Client.SendAsync(update);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);

        using HttpResponseMessage unarchived = await Client.SendAsync(Post($"{location}/unarchive", token));
        Assert.Equal(HttpStatusCode.OK, unarchived.StatusCode);
        using HttpResponseMessage unarchivedAgain = await Client.SendAsync(Post($"{location}/unarchive", token));
        Assert.Equal(HttpStatusCode.OK, unarchivedAgain.StatusCode);
    }

    [Fact]
    public async Task Subtasks_create_complete_reorder_and_delete()
    {
        await RegisterLoginAsync("remainder-subtasks@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateTodoAsync(token, "Parent");
        Uri location = created.Headers.Location!;
        Guid todoId = IdOf(location);

        Guid first = await CreateSubtaskAsync(token, todoId, "First");
        Guid second = await CreateSubtaskAsync(token, todoId, "Second");

        using HttpResponseMessage list = await Client.GetAsync($"/api/v1/todos/{todoId}/subtasks");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Contains("First", await list.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        using HttpRequestMessage complete = new(HttpMethod.Patch, $"/api/v1/todos/{todoId}/subtasks/{first}");
        complete.Headers.Add("X-XSRF-TOKEN", token);
        complete.Content = JsonContent.Create(new { isCompleted = true });
        using HttpResponseMessage completed = await Client.SendAsync(complete);
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);

        using HttpRequestMessage mismatch = new(HttpMethod.Put, $"/api/v1/todos/{todoId}/subtasks/order");
        mismatch.Headers.Add("X-XSRF-TOKEN", token);
        mismatch.Content = JsonContent.Create(new { ids = new[] { first } });
        using HttpResponseMessage mismatched = await Client.SendAsync(mismatch);
        Assert.Equal(HttpStatusCode.BadRequest, mismatched.StatusCode);

        using HttpRequestMessage reorder = new(HttpMethod.Put, $"/api/v1/todos/{todoId}/subtasks/order");
        reorder.Headers.Add("X-XSRF-TOKEN", token);
        reorder.Content = JsonContent.Create(new { ids = new[] { second, first } });
        using HttpResponseMessage reordered = await Client.SendAsync(reorder);
        Assert.Equal(HttpStatusCode.NoContent, reordered.StatusCode);

        using HttpRequestMessage delete = new(HttpMethod.Delete, $"/api/v1/todos/{todoId}/subtasks/{first}");
        delete.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage deleted = await Client.SendAsync(delete);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    [Fact]
    public async Task Bulk_update_applies_all_or_nothing()
    {
        await RegisterLoginAsync("remainder-bulk@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid first = IdOf((await CreateTodoAsync(token, "Bulk one")).Headers.Location!);
        Guid second = IdOf((await CreateTodoAsync(token, "Bulk two")).Headers.Location!);

        using HttpRequestMessage bulk = Post("/api/v1/todos/bulk", token);
        bulk.Content = JsonContent.Create(new { ids = new[] { first, second }, patch = new { priority = "Urgent" } });
        using HttpResponseMessage response = await Client.SendAsync(bulk);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        string json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("\"updated\":2", json);

        await using AppDbContext db = DbFixture.CreateContext();
        Assert.Equal(2, await db.TodoItems.CountAsync(
            t => (t.Id == first || t.Id == second) && t.Priority == TodoPriority.Urgent,
            TestContext.Current.CancellationToken));

        using HttpRequestMessage hidden = Post("/api/v1/todos/bulk", token);
        hidden.Content = JsonContent.Create(new { ids = new[] { first, Guid.CreateVersion7() }, patch = new { priority = "Low" } });
        using HttpResponseMessage hiddenResponse = await Client.SendAsync(hidden);
        Assert.Equal(HttpStatusCode.NotFound, hiddenResponse.StatusCode);
    }

    private async Task<Guid> CreateSubtaskAsync(string token, Guid todoId, string title)
    {
        using HttpRequestMessage request = Post($"/api/v1/todos/{todoId}/subtasks", token);
        request.Content = JsonContent.Create(new { title });
        using HttpResponseMessage response = await Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return IdOf(response.Headers.Location!);
    }

    private async Task<HttpResponseMessage> CreateTodoAsync(string token, string title)
    {
        using HttpRequestMessage request = Post("/api/v1/todos", token);
        request.Content = JsonContent.Create(new { title, priority = "Medium" });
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
