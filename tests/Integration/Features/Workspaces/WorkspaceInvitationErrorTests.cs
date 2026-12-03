using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Workspaces;

/// <summary>Covers the invitation authorization and validation branches.</summary>
[Collection("Postgres")]
[Trait("Category", "WorkspaceMembers")]
public sealed class WorkspaceInvitationErrorTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Unauthenticated_requests_are_rejected()
    {
        using HttpClient anon = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false,
        });

        // The inbox requires authentication; the API either challenges (401) or hides (404).
        HttpStatusCode status = (await anon.GetAsync("/api/v1/me/invitations")).StatusCode;
        Assert.True(status is HttpStatusCode.Unauthorized or HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Invite_validation_and_conflict_branches()
    {
        await RegisterLoginAsync("inv-err-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Inv Errors", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);

        // Owner cannot be invited.
        Assert.Equal(HttpStatusCode.BadRequest, (await InviteAsync(token, workspaceId, "owner-role@example.com", "Owner")).StatusCode);
        // Invalid email (too short).
        Assert.Equal(HttpStatusCode.BadRequest, (await InviteAsync(token, workspaceId, "ab", "Member")).StatusCode);

        using HttpResponseMessage invited = await InviteAsync(token, workspaceId, "pending-err@example.com", "Member");
        Assert.Equal(HttpStatusCode.Created, invited.StatusCode);
        Guid invitationId = IdOf(invited.Headers.Location!);

        // Duplicate pending invitation.
        Assert.Equal(HttpStatusCode.Conflict, (await InviteAsync(token, workspaceId, "pending-err@example.com", "Member")).StatusCode);

        // Cancel unknown and then a real one.
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync($"/api/v1/workspaces/{workspaceId}/invitations/{Guid.CreateVersion7()}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/workspaces/{workspaceId}/invitations/{invitationId}", token)).StatusCode);
        // Resend a cancelled invitation conflicts.
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync($"/api/v1/workspaces/{workspaceId}/invitations/{invitationId}/resend", token, new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync($"/api/v1/workspaces/{workspaceId}/invitations/{Guid.CreateVersion7()}/resend", token, new { })).StatusCode);
    }

    [Fact]
    public async Task Invite_requires_permission()
    {
        await RegisterLoginAsync("inv-err-owner2@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", ownerToken, new { name = "Inv Perm", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);

        using HttpClient guest = await RegisterLoginClientAsync("inv-err-guest@example.com");
        Guid guestId = await UserIdAsync("inv-err-guest@example.com");
        await SeedMembershipAsync(workspaceId, guestId, "Guest");
        string guestToken = await IssueAntiforgeryTokenAsync(guest);

        Assert.Equal(HttpStatusCode.Forbidden, (await InviteAsync(guestToken, workspaceId, "someone@example.com", "Member", guest)).StatusCode);
        using HttpResponseMessage list = await guest.GetAsync($"/api/v1/workspaces/{workspaceId}/invitations");
        Assert.Equal(HttpStatusCode.NotFound, list.StatusCode);

        guest.Dispose();
    }

    [Fact]
    public async Task Accept_and_reject_invalid_tokens()
    {
        await RegisterLoginAsync("inv-err-accept@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync("/api/v1/invitations/preview", token, new { token = "not-a-real-token" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync("/api/v1/invitations/accept", token, new { token = "not-a-real-token" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync("/api/v1/invitations/reject", token, new { token = "not-a-real-token" })).StatusCode);
    }

    private async Task<HttpResponseMessage> InviteAsync(string token, Guid workspaceId, string email, string role, HttpClient? client = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/workspaces/{workspaceId}/invitations");
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(new { email, role });
        return await (client ?? Client).SendAsync(request);
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PostAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> DeleteAsync(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return await Client.SendAsync(request);
    }

    private async Task<HttpClient> RegisterLoginClientAsync(string email)
    {
        HttpClient client = Factory.CreateClient(new WebApplicationFactoryClientOptions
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
