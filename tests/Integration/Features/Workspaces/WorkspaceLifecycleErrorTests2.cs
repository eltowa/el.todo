using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Workspaces;

/// <summary>Second batch of workspace lifecycle branches: update, delete and transfer success paths.</summary>
[Collection("Postgres")]
[Trait("Category", "WorkspaceLifecycle")]
public sealed class WorkspaceLifecycleErrorTests2(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Update_delete_and_transfer_success_paths()
    {
        Guid ownerId = await RegisterLoginAsync("ws2-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Lifecycle3", description = "before" });
        Guid workspaceId = IdOf(created.Headers.Location!);

        // Update name + description.
        string etag = await EtagAsync(workspaceId);
        using HttpRequestMessage update = Patch($"/api/v1/workspaces/{workspaceId}", token);
        update.Headers.IfMatch.ParseAdd(etag);
        update.Content = JsonContent.Create(new { name = "Lifecycle3 renamed", description = "after" });
        Assert.Equal(HttpStatusCode.OK, (await Client.SendAsync(update)).StatusCode);

        // List with pagination.
        using HttpResponseMessage list = await Client.GetAsync("/api/v1/workspaces?page=1&pageSize=5");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);

        // Transfer to a seeded member, then the old owner can leave.
        using HttpClient member = await RegisterLoginClientAsync("ws2-member@example.com");
        Guid memberId = await UserIdAsync("ws2-member@example.com");
        await SeedMembershipAsync(workspaceId, memberId, "Member");
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/transfer-ownership", token, new { targetUserId = memberId })).StatusCode);

        // The former owner (now Admin) can leave.
        using HttpRequestMessage leave = new(HttpMethod.Post, $"/api/v1/workspaces/{workspaceId}/leave");
        leave.Headers.Add("X-XSRF-TOKEN", token);
        Assert.Equal(HttpStatusCode.NoContent, (await Client.SendAsync(leave)).StatusCode);

        member.Dispose();
    }

    [Fact]
    public async Task Delete_with_confirmation_succeeds()
    {
        await RegisterLoginAsync("ws2-delete@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Delete Me", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);

        using HttpRequestMessage delete = new(HttpMethod.Delete, $"/api/v1/workspaces/{workspaceId}");
        delete.Headers.Add("X-XSRF-TOKEN", token);
        delete.Content = JsonContent.Create(new { confirmName = "Delete Me" });
        Assert.Equal(HttpStatusCode.NoContent, (await Client.SendAsync(delete)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync($"/api/v1/workspaces/{workspaceId}")).StatusCode);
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

    private async Task<HttpClient> RegisterLoginClientAsync(string email)
    {
        HttpClient client = Factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = true,
        });
        using HttpResponseMessage registered = await client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = "Strong Password 123", displayName = "Second User" });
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
        await using AppDbContext db = DbFixture.CreateContext();
        return await db.Users.AsNoTracking().Where(user => user.Email == email).Select(user => user.Id).FirstAsync(TestContext.Current.CancellationToken);
    }

    private async Task SeedMembershipAsync(Guid workspaceId, Guid userId, string role)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO app.workspace_members (id, workspace_id, user_id, role, status, joined_at) VALUES ({0}, {1}, {2}, {3}, 'Active', now())",
            new object[] { Guid.CreateVersion7(), workspaceId, userId, role },
            TestContext.Current.CancellationToken);
    }

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record RegisterResponse(Guid UserId);
}
