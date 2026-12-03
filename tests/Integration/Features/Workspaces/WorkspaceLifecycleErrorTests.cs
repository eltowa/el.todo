using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Workspaces;

/// <summary>Covers the lifecycle authorization, validation and concurrency branches.</summary>
[Collection("Postgres")]
[Trait("Category", "WorkspaceLifecycle")]
public sealed class WorkspaceLifecycleErrorTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Update_workspace_error_paths()
    {
        await RegisterLoginAsync("ws-err-update@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Lifecycle", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);

        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync($"/api/v1/workspaces/{Guid.CreateVersion7()}")).StatusCode);

        // Missing If-Match.
        using HttpRequestMessage noMatch = Patch($"/api/v1/workspaces/{workspaceId}", token);
        noMatch.Content = JsonContent.Create(new { name = "Changed" });
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.SendAsync(noMatch)).StatusCode);

        // Wrong If-Match.
        using HttpRequestMessage wrong = Patch($"/api/v1/workspaces/{workspaceId}", token);
        wrong.Headers.IfMatch.ParseAdd("W/\"999999\"");
        wrong.Content = JsonContent.Create(new { name = "Changed" });
        Assert.Equal(HttpStatusCode.Conflict, (await Client.SendAsync(wrong)).StatusCode);

        // Invalid name.
        string etag = await EtagAsync(workspaceId);
        using HttpRequestMessage invalid = Patch($"/api/v1/workspaces/{workspaceId}", token);
        invalid.Headers.IfMatch.ParseAdd(etag);
        invalid.Content = JsonContent.Create(new { name = "" });
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.SendAsync(invalid)).StatusCode);
    }

    [Fact]
    public async Task Archive_delete_and_transfer_error_paths()
    {
        await RegisterLoginAsync("ws-err-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Lifecycle2", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);

        Guid missing = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync($"/api/v1/workspaces/{missing}/archive", token, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync($"/api/v1/workspaces/{missing}", token, "x")).StatusCode);

        // Non-member cannot archive.
        using HttpClient stranger = await RegisterLoginClientAsync("ws-err-stranger@example.com");
        string strangerToken = await IssueAntiforgeryTokenAsync(stranger);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync($"/api/v1/workspaces/{workspaceId}/archive", strangerToken, null, stranger)).StatusCode);

        // Transfer errors: to self and to a non-member.
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/transfer-ownership", token, new { targetUserId = await UserIdAsync("ws-err-owner@example.com") })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/transfer-ownership", token, new { targetUserId = Guid.CreateVersion7() })).StatusCode);

        // Delete with the wrong confirmation name.
        Assert.Equal(HttpStatusCode.BadRequest, (await DeleteAsync($"/api/v1/workspaces/{workspaceId}", token, "Wrong")).StatusCode);

        stranger.Dispose();
    }

    private async Task<string> EtagAsync(Guid workspaceId)
    {
        using HttpResponseMessage response = await Client.GetAsync($"/api/v1/workspaces/{workspaceId}");
        return response.Headers.ETag!.ToString();
    }

    private static HttpRequestMessage Patch(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return request;
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PostAsync(string path, string token, object? body, HttpClient? client = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        if (body is not null) request.Content = JsonContent.Create(body);
        return await (client ?? Client).SendAsync(request);
    }

    private async Task<HttpResponseMessage> DeleteAsync(string path, string token, string confirmName)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(new { confirmName });
        return await Client.SendAsync(request);
    }

    private async Task<HttpClient> RegisterLoginClientAsync(string email)
    {
        HttpClient client = Factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = true,
        });
        using HttpResponseMessage registered = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = "Strong Password 123", displayName = "Second User" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        string confirm = Factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await client.PostAsJsonAsync("/api/v1/auth/confirm-email", new { userId = registration!.UserId, token = confirm });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        using HttpResponseMessage login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "Strong Password 123", persistent = false });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private async Task<Guid> UserIdAsync(string email)
    {
        await using var db = DbFixture.CreateContext();
        return await db.Users.AsNoTracking()
            .Where(user => user.Email == email)
            .Select(user => user.Id)
            .FirstAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<string> IssueAntiforgeryTokenAsync(HttpClient client)
    {
        using HttpResponseMessage response = await client.GetAsync("/api/v1/auth/antiforgery");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
        return body!.Token;
    }

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record RegisterResponse(Guid UserId);
    private sealed record AntiforgeryResponse(string Token);
}
