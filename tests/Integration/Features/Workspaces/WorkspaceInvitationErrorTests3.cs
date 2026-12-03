using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Workspaces;

/// <summary>Covers invitation permission, duplicate and archived-workspace branches.</summary>
[Collection("Postgres")]
[Trait("Category", "WorkspaceMembers")]
public sealed class WorkspaceInvitationErrorTests3(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Admin_can_only_invite_members_or_guests()
    {
        await RegisterLoginAsync("inv3-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(ownerToken);

        using HttpClient admin = await RegisterLoginClientAsync("inv3-admin@example.com");
        Guid adminId = await UserIdAsync("inv3-admin@example.com");
        await SeedMembershipAsync(workspaceId, adminId, "Admin");
        string adminToken = await IssueAntiforgeryTokenAsync(admin);

        Assert.Equal(HttpStatusCode.BadRequest, (await InviteAsync(adminToken, workspaceId, "another-admin@example.com", "Admin", admin)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await InviteAsync(adminToken, workspaceId, "guest-invite@example.com", "Guest", admin)).StatusCode);
        admin.Dispose();
    }

    [Fact]
    public async Task Duplicate_membership_and_archived_workspace()
    {
        await RegisterLoginAsync("inv3-owner2@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(ownerToken);

        using HttpClient member = await RegisterLoginClientAsync("inv3-member@example.com");
        Guid memberId = await UserIdAsync("inv3-member@example.com");
        await SeedMembershipAsync(workspaceId, memberId, "Member");

        // Inviting an existing member conflicts.
        Assert.Equal(HttpStatusCode.Conflict, (await InviteAsync(ownerToken, workspaceId, "inv3-member@example.com", "Member")).StatusCode);

        // Resend a pending invitation succeeds.
        using HttpResponseMessage invited = await InviteAsync(ownerToken, workspaceId, "inv3-pending@example.com", "Member");
        Guid invitationId = IdOf(invited.Headers.Location!);
        Assert.Equal(HttpStatusCode.Accepted, (await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/invitations/{invitationId}/resend", ownerToken, new { })).StatusCode);

        // Archived workspaces reject new invitations (permission is read-only once archived).
        using HttpRequestMessage archive = new(HttpMethod.Post, $"/api/v1/workspaces/{workspaceId}/archive");
        archive.Headers.Add("X-XSRF-TOKEN", ownerToken);
        Assert.Equal(HttpStatusCode.OK, (await Client.SendAsync(archive)).StatusCode);
        HttpStatusCode archivedInvite = (await InviteAsync(ownerToken, workspaceId, "inv3-late@example.com", "Member")).StatusCode;
        Assert.True(archivedInvite is HttpStatusCode.Conflict or HttpStatusCode.Forbidden);

        member.Dispose();
    }

    private async Task<Guid> CreateWorkspaceAsync(string token)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Inv3 WS", description = (string?)null });
        return IdOf(response.Headers.Location!);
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

    private async Task<HttpClient> RegisterLoginClientAsync(string email)
    {
        HttpClient client = Factory.CreateClient(new WebApplicationFactoryClientOptions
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
