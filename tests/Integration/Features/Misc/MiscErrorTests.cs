using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Misc;

/// <summary>Covers the not-found and validation branches of notifications, assignments, tags, archive and sessions.</summary>
[Collection("Postgres")]
[Trait("Category", "Misc")]
public sealed class MiscErrorTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Notification_error_paths()
    {
        await RegisterLoginAsync("misc-notif@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync($"/api/v1/notifications/{Guid.CreateVersion7()}/read", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync("/api/v1/notifications/read-all", token)).StatusCode);

        // A mandatory category cannot be disabled.
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync("/api/v1/notifications/preferences", token, new
        {
            preferences = new[] { new { category = "SecurityAlert", inAppEnabled = false, emailEnabled = true } }
        })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await PutJsonAsync("/api/v1/notifications/preferences", token, new
        {
            preferences = new[] { new { category = "Mention", inAppEnabled = true, emailEnabled = false } }
        })).StatusCode);
    }

    [Fact]
    public async Task Assignment_error_paths()
    {
        await RegisterLoginAsync("misc-assign@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid todoId = await CreateTodoAsync(token, workspaceId);

        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync($"/api/v1/todos/{Guid.CreateVersion7()}/assignees", token, new { userId = Guid.CreateVersion7() })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync($"/api/v1/todos/{todoId}/assignees", token, new { userId = Guid.CreateVersion7() })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/todos/{todoId}/assignees/{Guid.CreateVersion7()}", token)).StatusCode);

        using HttpResponseMessage assigned = await Client.GetAsync("/api/v1/me/assigned-todos");
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
    }

    [Fact]
    public async Task Todo_tag_error_paths()
    {
        await RegisterLoginAsync("misc-tags@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid todoId = await CreateTodoAsync(token, workspaceId);

        Assert.Equal(HttpStatusCode.NotFound, (await PutAsync($"/api/v1/todos/{Guid.CreateVersion7()}/tags/{Guid.CreateVersion7()}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PutAsync($"/api/v1/todos/{todoId}/tags/{Guid.CreateVersion7()}", token)).StatusCode);
    }

    [Fact]
    public async Task Archive_error_paths()
    {
        await RegisterLoginAsync("misc-archive@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid todoId = await CreateTodoAsync(token, null);

        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync($"/api/v1/todos/{Guid.CreateVersion7()}/archive", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync($"/api/v1/todos/{Guid.CreateVersion7()}/unarchive", token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostAsync($"/api/v1/todos/{todoId}/archive", token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostAsync($"/api/v1/todos/{todoId}/unarchive", token)).StatusCode);
    }

    [Fact]
    public async Task Session_error_paths()
    {
        await RegisterLoginAsync("misc-session@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync($"/api/v1/me/sessions/{Guid.CreateVersion7()}", token)).StatusCode);

        // Revoke-others requires the current password.
        using HttpResponseMessage wrongPassword = await DeleteJsonAsync("/api/v1/me/sessions", token, new { password = "wrong" });
        Assert.Equal(HttpStatusCode.BadRequest, wrongPassword.StatusCode);
        using HttpResponseMessage revokeOthers = await DeleteJsonAsync("/api/v1/me/sessions", token, new { password = "Strong Password 123" });
        Assert.Equal(HttpStatusCode.NoContent, revokeOthers.StatusCode);
    }

    private async Task<Guid> CreateWorkspaceAsync(string token)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Misc WS", description = (string?)null });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return IdOf(response.Headers.Location!);
    }

    private async Task<Guid> CreateTodoAsync(string token, Guid? workspaceId)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/todos", token, new { title = "Misc task", description = (string?)null, priority = "Medium", workspaceId });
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

    private async Task<HttpResponseMessage> PostAsync(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PutJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path);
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

    private async Task<HttpResponseMessage> DeleteAsync(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> DeleteJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);
}
