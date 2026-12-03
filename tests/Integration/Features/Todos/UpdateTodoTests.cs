using System.Net;
using System.Net.Http.Json;
using System.Text;

using Api.Domain.Todos;

using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Todos;

[Collection("Postgres")]
public sealed class UpdateTodoTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task UpdateRequiresIfMatchAndRejectsStaleETagAndInvalidLengths()
    {
        await RegisterLoginAsync("update-owner@example.com");
        string antiforgery = await IssueAntiforgeryTokenAsync();

        using HttpRequestMessage createTodo = new(HttpMethod.Post, "/api/v1/todos");
        createTodo.Headers.Add("X-XSRF-TOKEN", antiforgery);
        createTodo.Content = JsonContent.Create(new { title = "Before", description = "old", priority = "Low" });
        using HttpResponseMessage created = await Client.SendAsync(createTodo);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var location = created.Headers.Location!;

        using HttpResponseMessage detail = await Client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var etag = detail.Headers.ETag!;

        using HttpRequestMessage missing = new(HttpMethod.Patch, location);
        missing.Headers.Add("X-XSRF-TOKEN", antiforgery);
        missing.Content = JsonContent.Create(new { title = "After" });
        using HttpResponseMessage missingResponse = await Client.SendAsync(missing);
        Assert.Equal(HttpStatusCode.BadRequest, missingResponse.StatusCode);

        using HttpRequestMessage valid = new(HttpMethod.Patch, location);
        valid.Headers.Add("X-XSRF-TOKEN", antiforgery);
        valid.Headers.IfMatch.ParseAdd(etag.ToString());
        valid.Content = JsonContent.Create(new
        {
            title = new string('t', 200),
            description = new string('d', 10_000),
            priority = "High",
            status = "InProgress"
        });
        using HttpResponseMessage validResponse = await Client.SendAsync(valid);
        Assert.Equal(HttpStatusCode.OK, validResponse.StatusCode);
        Assert.NotNull(validResponse.Headers.ETag);

        using HttpRequestMessage stale = new(HttpMethod.Patch, location);
        stale.Headers.Add("X-XSRF-TOKEN", antiforgery);
        stale.Headers.IfMatch.ParseAdd(etag.ToString());
        stale.Content = JsonContent.Create(new { title = "Stale" });
        using HttpResponseMessage staleResponse = await Client.SendAsync(stale);
        Assert.Equal(HttpStatusCode.Conflict, staleResponse.StatusCode);

        using HttpRequestMessage invalidTitle = new(HttpMethod.Patch, location);
        invalidTitle.Headers.Add("X-XSRF-TOKEN", antiforgery);
        invalidTitle.Headers.IfMatch.ParseAdd(validResponse.Headers.ETag!.ToString());
        invalidTitle.Content = JsonContent.Create(new { title = new string('t', 201) });
        using HttpResponseMessage invalidTitleResponse = await Client.SendAsync(invalidTitle);
        Assert.Equal(HttpStatusCode.BadRequest, invalidTitleResponse.StatusCode);

        using HttpRequestMessage invalidDescription = new(HttpMethod.Patch, location);
        invalidDescription.Headers.Add("X-XSRF-TOKEN", antiforgery);
        invalidDescription.Content = JsonContent.Create(new { description = new string('d', 10_001) });
        invalidDescription.Headers.IfMatch.ParseAdd(validResponse.Headers.ETag!.ToString());
        using HttpResponseMessage invalidDescriptionResponse = await Client.SendAsync(invalidDescription);
        Assert.Equal(HttpStatusCode.BadRequest, invalidDescriptionResponse.StatusCode);
    }

    [Fact]
    public async Task UpdateHidesAnotherUsersTodo()
    {
        await RegisterLoginAsync("update-owner-2@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/todos");
        create.Headers.Add("X-XSRF-TOKEN", ownerToken);
        create.Content = JsonContent.Create(new { title = "Private", priority = "Low" });
        using HttpResponseMessage created = await Client.SendAsync(create);
        var location = created.Headers.Location!;

        await RegisterLoginAsync("update-other@example.com");
        string otherToken = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage update = new(HttpMethod.Patch, location);
        update.Headers.Add("X-XSRF-TOKEN", otherToken);
        update.Headers.IfMatch.ParseAdd("W/\"1\"");
        update.Content = JsonContent.Create(new { title = "No access" });
        using HttpResponseMessage hidden = await Client.SendAsync(update);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
    }

    [Fact]
    public async Task PatchRejectsTitleNullAndClearsDescriptionAndDueAt()
    {
        await RegisterLoginAsync("update-clear@example.com");
        string antiforgery = await IssueAntiforgeryTokenAsync();

        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/todos");
        create.Headers.Add("X-XSRF-TOKEN", antiforgery);
        create.Content = JsonContent.Create(new
        {
            title = "Clearable",
            description = "old",
            dueAt = new DateTimeOffset(2027, 1, 2, 0, 0, 0, TimeSpan.Zero),
            priority = "Low"
        });
        using HttpResponseMessage created = await Client.SendAsync(create);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Uri location = created.Headers.Location!;
        using HttpResponseMessage detail = await Client.GetAsync(location);
        string etag = detail.Headers.ETag!.ToString();

        using HttpRequestMessage titleNull = new(HttpMethod.Patch, location);
        titleNull.Headers.Add("X-XSRF-TOKEN", antiforgery);
        titleNull.Headers.IfMatch.ParseAdd(etag);
        titleNull.Content = new StringContent("""{"title":null}""", Encoding.UTF8, "application/json");
        using HttpResponseMessage titleNullResponse = await Client.SendAsync(titleNull);
        Assert.Equal(HttpStatusCode.BadRequest, titleNullResponse.StatusCode);

        using HttpRequestMessage clear = new(HttpMethod.Patch, location);
        clear.Headers.Add("X-XSRF-TOKEN", antiforgery);
        clear.Headers.IfMatch.ParseAdd(etag);
        clear.Content = new StringContent("""{"description":null,"dueAt":null}""", Encoding.UTF8, "application/json");
        using HttpResponseMessage clearResponse = await Client.SendAsync(clear);
        Assert.Equal(HttpStatusCode.OK, clearResponse.StatusCode);

        using HttpResponseMessage clearedDetail = await Client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, clearedDetail.StatusCode);
        string json = await clearedDetail.Content.ReadAsStringAsync();
        Assert.Contains("\"description\":null", json);
        Assert.Contains("\"dueAt\":null", json);
    }

    [Fact]
    public async Task PatchRejectsNumericEnumsAndCompletedTransitions()
    {
        await RegisterLoginAsync("update-enums@example.com");
        string antiforgery = await IssueAntiforgeryTokenAsync();

        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/todos");
        create.Headers.Add("X-XSRF-TOKEN", antiforgery);
        create.Content = JsonContent.Create(new { title = "Enum todo", priority = "Low" });
        using HttpResponseMessage created = await Client.SendAsync(create);
        Uri location = created.Headers.Location!;
        using HttpResponseMessage detail = await Client.GetAsync(location);
        string etag = detail.Headers.ETag!.ToString();

        foreach (string json in new[]
        {
            """{"priority":999}""",
            """{"status":999}""",
            """{"status":"Completed"}"""
        })
        {
            using HttpRequestMessage request = new(HttpMethod.Patch, location);
            request.Headers.Add("X-XSRF-TOKEN", antiforgery);
            request.Headers.IfMatch.ParseAdd(etag);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await Client.SendAsync(request);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    [Fact]
    public async Task InProgressCanMoveBackToPending()
    {
        await RegisterLoginAsync("update-status@example.com");
        string antiforgery = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/todos");
        create.Headers.Add("X-XSRF-TOKEN", antiforgery);
        create.Content = JsonContent.Create(new { title = "Status", priority = "Medium" });
        using HttpResponseMessage created = await Client.SendAsync(create);
        Uri location = created.Headers.Location!;

        using HttpResponseMessage detail1 = await Client.GetAsync(location);
        string etag1 = detail1.Headers.ETag!.ToString();
        using HttpRequestMessage start = new(HttpMethod.Patch, location);
        start.Headers.Add("X-XSRF-TOKEN", antiforgery);
        start.Headers.IfMatch.ParseAdd(etag1);
        start.Content = JsonContent.Create(new { status = "InProgress" });
        using HttpResponseMessage started = await Client.SendAsync(start);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        string etag2 = started.Headers.ETag!.ToString();

        using HttpRequestMessage pending = new(HttpMethod.Patch, location);
        pending.Headers.Add("X-XSRF-TOKEN", antiforgery);
        pending.Headers.IfMatch.ParseAdd(etag2);
        pending.Content = JsonContent.Create(new { status = "Pending" });
        using HttpResponseMessage pendingResponse = await Client.SendAsync(pending);
        Assert.Equal(HttpStatusCode.OK, pendingResponse.StatusCode);
    }

    [Fact]
    public async Task ConcurrentPatchRequestsProduceOneSuccessAndOneConflict()
    {
        await RegisterLoginAsync("update-race@example.com");
        string antiforgery = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/todos");
        create.Headers.Add("X-XSRF-TOKEN", antiforgery);
        create.Content = JsonContent.Create(new { title = "Race", priority = "Medium" });
        using HttpResponseMessage created = await Client.SendAsync(create);
        Uri location = created.Headers.Location!;
        using HttpResponseMessage detail = await Client.GetAsync(location);
        string etag = detail.Headers.ETag!.ToString();

        HttpRequestMessage One()
        {
            var request = new HttpRequestMessage(HttpMethod.Patch, location);
            request.Headers.Add("X-XSRF-TOKEN", antiforgery);
            request.Headers.IfMatch.ParseAdd(etag);
            request.Content = JsonContent.Create(new { title = "One" });
            return request;
        }
        HttpRequestMessage Two()
        {
            var request = new HttpRequestMessage(HttpMethod.Patch, location);
            request.Headers.Add("X-XSRF-TOKEN", antiforgery);
            request.Headers.IfMatch.ParseAdd(etag);
            request.Content = JsonContent.Create(new { title = "Two" });
            return request;
        }

        using HttpRequestMessage a = One();
        using HttpRequestMessage b = Two();
        Task<HttpResponseMessage> aTask = Client.SendAsync(a);
        Task<HttpResponseMessage> bTask = Client.SendAsync(b);
        using HttpResponseMessage aResponse = await aTask;
        using HttpResponseMessage bResponse = await bTask;
        var statuses = new[] { aResponse.StatusCode, bResponse.StatusCode };
        Assert.Contains(HttpStatusCode.OK, statuses);
        Assert.Contains(HttpStatusCode.Conflict, statuses);
    }

    [Theory]
    [InlineData("Pending")]
    [InlineData("InProgress")]
    public async Task PatchRequestingCompletedFromEditableStatusIsBadRequest(string startStatus)
    {
        await RegisterLoginAsync($"update-complete-{startStatus}@example.com");
        string antiforgery = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/todos");
        create.Headers.Add("X-XSRF-TOKEN", antiforgery);
        create.Content = JsonContent.Create(new { title = "Completion boundary", priority = "Medium" });
        using HttpResponseMessage created = await Client.SendAsync(create);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Uri location = created.Headers.Location!;

        using HttpResponseMessage detail = await Client.GetAsync(location);
        string etag = detail.Headers.ETag!.ToString();
        using HttpRequestMessage request = new(HttpMethod.Patch, location);
        request.Headers.Add("X-XSRF-TOKEN", antiforgery);
        request.Headers.IfMatch.ParseAdd(etag);
        request.Content = JsonContent.Create(new { status = startStatus });
        using HttpResponseMessage startResponse = await Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, startResponse.StatusCode);
        string startEtag = startResponse.Headers.ETag!.ToString();

        using HttpRequestMessage completed = new(HttpMethod.Patch, location);
        completed.Headers.Add("X-XSRF-TOKEN", antiforgery);
        completed.Headers.IfMatch.ParseAdd(startEtag);
        completed.Content = JsonContent.Create(new { status = "Completed" });
        using HttpResponseMessage completedResponse = await Client.SendAsync(completed);
        Assert.Equal(HttpStatusCode.BadRequest, completedResponse.StatusCode);
        var problem = await completedResponse.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.Equal("use_complete_endpoint", problem!.Code);
    }

    [Theory]
    [InlineData("Pending")]
    [InlineData("InProgress")]
    public async Task PatchFromCompletedTodoToAnotherStatusIsConflict(string targetStatus)
    {
        Guid userId = await RegisterLoginAsync($"update-completed-{targetStatus}@example.com");
        string antiforgery = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/todos");
        create.Headers.Add("X-XSRF-TOKEN", antiforgery);
        create.Content = JsonContent.Create(new { title = "Already complete", priority = "Medium" });
        using HttpResponseMessage created = await Client.SendAsync(create);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Uri location = created!.Headers.Location!;
        Guid todoId = Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

        await using (var db = DbFixture.CreateContext())
        {
            TodoItem? todo = await db.TodoItems.SingleAsync(x => x.Id == todoId);
            Assert.True(todo.Complete(userId, new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero)));
            await db.SaveChangesAsync();
        }

        using HttpResponseMessage detail = await Client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        string etag = detail.Headers.ETag!.ToString();
        using HttpRequestMessage request = new(HttpMethod.Patch, location);
        request.Headers.Add("X-XSRF-TOKEN", antiforgery);
        request.Headers.IfMatch.ParseAdd(etag);
        request.Content = JsonContent.Create(new { status = targetStatus });
        using HttpResponseMessage response = await Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.Equal("invalid_state_transition", problem!.Code);
    }

    private sealed record ProblemResponse(string Code);
}
