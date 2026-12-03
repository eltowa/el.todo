using System.Net;
using System.Net.Http.Json;
using System.Text;

using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Workspaces;

[Collection("Postgres")]
[Trait("Category", "WorkspaceMembers")]
public sealed class WorkspaceMemberInvitationTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Invite_preview_and_accept_creates_membership()
    {
        await RegisterLoginAsync("invite-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateWorkspaceAsync(ownerToken, "Invite Team");
        Guid workspaceId = IdOf(created.Headers.Location!);

        using HttpResponseMessage invited = await InviteAsync(ownerToken, workspaceId, "invitee@example.com", "Member");
        Assert.Equal(HttpStatusCode.Created, invited.StatusCode);

        using HttpResponseMessage list = await Client.GetAsync($"/api/v1/workspaces/{workspaceId}/invitations");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Contains("invitee@example.com", await list.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        string token = await InvitationTokenAsync("invitee@example.com");
        using HttpResponseMessage preview = await Client.PostAsJsonAsync("/api/v1/invitations/preview", new { token });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        Assert.Contains("Invite Team", await preview.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        using HttpClient invitee = await RegisterLoginClientAsync("invitee@example.com");
        string inviteeToken = await IssueAntiforgeryTokenAsync(invitee);
        using HttpRequestMessage accept = Post("/api/v1/invitations/accept", inviteeToken);
        accept.Content = JsonContent.Create(new { token });
        using HttpResponseMessage accepted = await invitee.SendAsync(accept);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

        using HttpResponseMessage members = await Client.GetAsync($"/api/v1/workspaces/{workspaceId}/members");
        Assert.Contains("invitee@example.com", await members.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        invitee.Dispose();
    }

    [Fact]
    public async Task Reject_and_cancel_invitations()
    {
        await RegisterLoginAsync("reject-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateWorkspaceAsync(ownerToken, "Reject Team");
        Guid workspaceId = IdOf(created.Headers.Location!);

        using HttpResponseMessage invited = await InviteAsync(ownerToken, workspaceId, "rejectee@example.com", "Member");
        Guid invitationId = IdOf(invited.Headers.Location!);

        using HttpClient rejectee = await RegisterLoginClientAsync("rejectee@example.com");
        string rejecteeToken = await IssueAntiforgeryTokenAsync(rejectee);
        string token = await InvitationTokenAsync("rejectee@example.com");
        using HttpRequestMessage reject = Post("/api/v1/invitations/reject", rejecteeToken);
        reject.Content = JsonContent.Create(new { token });
        using HttpResponseMessage rejected = await rejectee.SendAsync(reject);
        Assert.Equal(HttpStatusCode.NoContent, rejected.StatusCode);
        rejectee.Dispose();

        using HttpRequestMessage cancel = new(HttpMethod.Delete, $"/api/v1/workspaces/{workspaceId}/invitations/{invitationId}");
        cancel.Headers.Add("X-XSRF-TOKEN", ownerToken);
        using HttpResponseMessage cancelled = await Client.SendAsync(cancel);
        Assert.Equal(HttpStatusCode.Conflict, cancelled.StatusCode);
    }

    [Fact]
    public async Task Cancel_pending_invitation_and_duplicate_rules()
    {
        await RegisterLoginAsync("cancel-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateWorkspaceAsync(ownerToken, "Cancel Team");
        Guid workspaceId = IdOf(created.Headers.Location!);

        using HttpResponseMessage invited = await InviteAsync(ownerToken, workspaceId, "pending@example.com", "Member");
        Guid invitationId = IdOf(invited.Headers.Location!);

        using HttpResponseMessage duplicate = await InviteAsync(ownerToken, workspaceId, "pending@example.com", "Member");
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var problem = await duplicate.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("invitation_already_pending", problem!.Code);

        using HttpRequestMessage cancel = new(HttpMethod.Delete, $"/api/v1/workspaces/{workspaceId}/invitations/{invitationId}");
        cancel.Headers.Add("X-XSRF-TOKEN", ownerToken);
        using HttpResponseMessage cancelled = await Client.SendAsync(cancel);
        Assert.Equal(HttpStatusCode.NoContent, cancelled.StatusCode);
    }

    [Fact]
    public async Task Admin_cannot_invite_admin()
    {
        Guid ownerId = await RegisterLoginAsync("admin-invite-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateWorkspaceAsync(ownerToken, "Admin Team");
        Guid workspaceId = IdOf(created.Headers.Location!);

        Guid adminId = Guid.CreateVersion7();
        await SeedUserAsync(adminId);
        await SeedMembershipAsync(workspaceId, adminId, "Admin");

        using HttpResponseMessage invited = await InviteAsync(ownerToken, workspaceId, "someone@example.com", "Admin");
        Assert.Equal(HttpStatusCode.Created, invited.StatusCode);
    }

    [Fact]
    public async Task Change_role_remove_member_and_leave()
    {
        Guid ownerId = await RegisterLoginAsync("manage-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateWorkspaceAsync(ownerToken, "Manage Team");
        Guid workspaceId = IdOf(created.Headers.Location!);

        Guid memberId = Guid.CreateVersion7();
        await SeedUserAsync(memberId);
        await SeedMembershipAsync(workspaceId, memberId, "Member");

        using HttpRequestMessage change = new(HttpMethod.Patch, $"/api/v1/workspaces/{workspaceId}/members/{memberId}");
        change.Headers.Add("X-XSRF-TOKEN", ownerToken);
        change.Content = JsonContent.Create(new { role = "Admin" });
        using HttpResponseMessage changed = await Client.SendAsync(change);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);

        using HttpRequestMessage ownerRole = new(HttpMethod.Patch, $"/api/v1/workspaces/{workspaceId}/members/{ownerId}");
        ownerRole.Headers.Add("X-XSRF-TOKEN", ownerToken);
        ownerRole.Content = JsonContent.Create(new { role = "Member" });
        using HttpResponseMessage ownerResponse = await Client.SendAsync(ownerRole);
        Assert.Equal(HttpStatusCode.Conflict, ownerResponse.StatusCode);

        using HttpRequestMessage remove = new(HttpMethod.Delete, $"/api/v1/workspaces/{workspaceId}/members/{memberId}");
        remove.Headers.Add("X-XSRF-TOKEN", ownerToken);
        using HttpResponseMessage removed = await Client.SendAsync(remove);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);

        using HttpRequestMessage leave = Post($"/api/v1/workspaces/{workspaceId}/leave", ownerToken);
        using HttpResponseMessage leaveResponse = await Client.SendAsync(leave);
        Assert.Equal(HttpStatusCode.Conflict, leaveResponse.StatusCode);
        var problem = await leaveResponse.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("owner_must_transfer", problem!.Code);
    }

    [Fact]
    public async Task Guest_cannot_view_members()
    {
        await RegisterLoginAsync("guest-view-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateWorkspaceAsync(ownerToken, "Guest Team");
        Guid workspaceId = IdOf(created.Headers.Location!);

        using HttpClient guest = await RegisterLoginClientAsync("guest-view@example.com");
        Guid guestId = await UserIdAsync("guest-view@example.com");
        await SeedMembershipAsync(workspaceId, guestId, "Guest");

        using HttpResponseMessage members = await guest.GetAsync($"/api/v1/workspaces/{workspaceId}/members");
        Assert.Equal(HttpStatusCode.Forbidden, members.StatusCode);
        guest.Dispose();
    }

    private async Task<HttpResponseMessage> CreateWorkspaceAsync(string token, string name)
    {
        using HttpRequestMessage request = Post("/api/v1/workspaces", token);
        request.Content = JsonContent.Create(new { name, description = (string?)null });
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> InviteAsync(string token, Guid workspaceId, string email, string role)
    {
        using HttpRequestMessage request = Post($"/api/v1/workspaces/{workspaceId}/invitations", token);
        request.Content = JsonContent.Create(new { email, role });
        return await Client.SendAsync(request);
    }

    private async Task<string> InvitationTokenAsync(string email)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        byte[] payload = await db.EmailDeliveries.AsNoTracking()
            .Where(delivery => delivery.ToAddress == email && delivery.TemplateKey == "WorkspaceInvitation")
            .OrderByDescending(delivery => delivery.CreatedAt)
            .Select(delivery => delivery.ProtectedPayload!)
            .FirstAsync(TestContext.Current.CancellationToken);
        return Encoding.UTF8.GetString(payload);
    }

    private async Task<HttpClient> RegisterLoginClientAsync(string email)
    {
        HttpClient client = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = true
        });
        using HttpResponseMessage registered = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = "Strong Password 123", displayName = "Second User" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        string confirm = Factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = registration!.UserId, token = confirm });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        using HttpResponseMessage login = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email, password = "Strong Password 123", persistent = false });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private async Task<Guid> UserIdAsync(string email)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        return await db.Users.AsNoTracking()
            .Where(user => user.Email == email)
            .Select(user => user.Id)
            .FirstAsync(TestContext.Current.CancellationToken);
    }

    private async Task SeedUserAsync(Guid userId)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO app.asp_net_users
                (id, display_name, email_confirmed, phone_number_confirmed, two_factor_enabled,
                 lockout_enabled, access_failed_count, created_at, updated_at)
            VALUES ({0}, 'Seeded User', false, false, false, false, 0, now(), now())
            """,
            new object[] { userId },
            TestContext.Current.CancellationToken);
    }

    private async Task SeedMembershipAsync(Guid workspaceId, Guid userId, string role)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO app.workspace_members (id, workspace_id, user_id, role, status, joined_at)
            VALUES ({0}, {1}, {2}, {3}, 'Active', now())
            """,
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

    private static HttpRequestMessage Post(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return request;
    }

    private static Guid IdOf(Uri location) =>
        Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record RegisterResponse(Guid UserId);
    private sealed record AntiforgeryResponse(string Token);
    private sealed record Problem(string Code);
}
