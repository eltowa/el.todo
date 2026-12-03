using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Workspaces;

/// <summary>Covers workspace member listing, role-change and removal branches.</summary>
[Collection("Postgres")]
[Trait("Category", "WorkspaceMembers")]
public sealed class WorkspaceMemberCoverageTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Member_list_visibility_depends_on_role()
    {
        await RegisterLoginAsync("wm-list-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token, "WM List");

        await SeedMemberAsync(workspaceId, "wm-list-member@example.com", "Member");
        await SeedMemberAsync(workspaceId, "wm-list-guest@example.com", "Guest");

        using HttpClient member = await LoginClientAsync("wm-list-member@example.com");
        using HttpResponseMessage listed = await member.GetAsync($"/api/v1/workspaces/{workspaceId}/members");
        Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        // Members cannot see other members' email addresses.
        using JsonDocument body = JsonDocument.Parse(await listed.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.All(body.RootElement.GetProperty("items").EnumerateArray(), item =>
            Assert.Equal(JsonValueKind.Null, item.GetProperty("email").ValueKind));

        using HttpClient guest = await LoginClientAsync("wm-list-guest@example.com");
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync($"/api/v1/workspaces/{workspaceId}/members")).StatusCode);
    }

    [Fact]
    public async Task Role_change_guards()
    {
        await RegisterLoginAsync("wm-role-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token, "WM Role");
        Guid ownerId = await UserIdAsync("wm-role-owner@example.com");

        Guid memberId = await SeedMemberAsync(workspaceId, "wm-role-member@example.com", "Member");
        Guid adminId = await SeedMemberAsync(workspaceId, "wm-role-admin@example.com", "Admin");
        Guid otherAdminId = await SeedMemberAsync(workspaceId, "wm-role-admin2@example.com", "Admin");

        // A plain member cannot manage members.
        using HttpClient member = await LoginClientAsync("wm-role-member@example.com");
        string memberToken = await IssueAntiforgeryTokenAsync(member);
        Assert.Equal(HttpStatusCode.Forbidden, (await PatchJsonAsync(
            $"/api/v1/workspaces/{workspaceId}/members/{memberId}", memberToken, new { role = "Admin" }, member)).StatusCode);

        // The owner cannot be demoted.
        Assert.Equal(HttpStatusCode.Conflict, (await PatchJsonAsync(
            $"/api/v1/workspaces/{workspaceId}/members/{ownerId}", token, new { role = "Member" })).StatusCode);

        // An admin cannot change their own role or another admin's role.
        using HttpClient admin = await LoginClientAsync("wm-role-admin@example.com");
        string adminToken = await IssueAntiforgeryTokenAsync(admin);
        Assert.Equal(HttpStatusCode.Conflict, (await PatchJsonAsync(
            $"/api/v1/workspaces/{workspaceId}/members/{adminId}", adminToken, new { role = "Member" }, admin)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PatchJsonAsync(
            $"/api/v1/workspaces/{workspaceId}/members/{otherAdminId}", adminToken, new { role = "Member" }, admin)).StatusCode);

        // An unchanged role is a no-op success.
        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync(
            $"/api/v1/workspaces/{workspaceId}/members/{memberId}", token, new { role = "Member" })).StatusCode);
    }

    [Fact]
    public async Task Member_removal_guards_and_success()
    {
        await RegisterLoginAsync("wm-del-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token, "WM Delete");
        Guid ownerId = await UserIdAsync("wm-del-owner@example.com");

        Guid memberId = await SeedMemberAsync(workspaceId, "wm-del-member@example.com", "Member");
        Guid adminId = await SeedMemberAsync(workspaceId, "wm-del-admin@example.com", "Admin");
        Guid otherAdminId = await SeedMemberAsync(workspaceId, "wm-del-admin2@example.com", "Admin");

        // A plain member cannot remove anyone.
        using HttpClient member = await LoginClientAsync("wm-del-member@example.com");
        string memberToken = await IssueAntiforgeryTokenAsync(member);
        Assert.Equal(HttpStatusCode.Forbidden, (await DeleteAsync(
            $"/api/v1/workspaces/{workspaceId}/members/{adminId}", memberToken, member)).StatusCode);

        // The owner cannot be removed.
        Assert.Equal(HttpStatusCode.Conflict, (await DeleteAsync(
            $"/api/v1/workspaces/{workspaceId}/members/{ownerId}", token)).StatusCode);

        // An admin cannot remove themselves or another admin.
        using HttpClient admin = await LoginClientAsync("wm-del-admin@example.com");
        string adminToken = await IssueAntiforgeryTokenAsync(admin);
        Assert.Equal(HttpStatusCode.Conflict, (await DeleteAsync(
            $"/api/v1/workspaces/{workspaceId}/members/{adminId}", adminToken, admin)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await DeleteAsync(
            $"/api/v1/workspaces/{workspaceId}/members/{otherAdminId}", adminToken, admin)).StatusCode);

        // The owner removes a member.
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync(
            $"/api/v1/workspaces/{workspaceId}/members/{memberId}", token)).StatusCode);
    }

    private async Task<Guid> CreateWorkspaceAsync(string token, string name)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/workspaces", token, new { name, description = (string?)null });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return IdOf(response.Headers.Location!);
    }

    private async Task<Guid> SeedMemberAsync(Guid workspaceId, string email, string role)
    {
        using HttpResponseMessage registered = await Client.PostAsJsonAsync(
            "/api/v1/auth/register", new { email, password = "Strong Password 123", displayName = "Member" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var body = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        Guid userId = body!.UserId;
        string confirmation = Factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await Client.PostAsJsonAsync(
            "/api/v1/auth/confirm-email", new { userId, token = confirmation });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);

        await using AppDbContext db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO app.workspace_members (id, workspace_id, user_id, role, status, joined_at) VALUES ({0}, {1}, {2}, {3}, 'Active', now())",
            new object[] { Guid.CreateVersion7(), workspaceId, userId, role },
            TestContext.Current.CancellationToken);
        return userId;
    }

    private async Task<Guid> UserIdAsync(string email)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        return await db.Users.AsNoTracking()
            .Where(user => user.Email == email)
            .Select(user => user.Id)
            .FirstAsync(TestContext.Current.CancellationToken);
    }

    private async Task<HttpClient> LoginClientAsync(string email)
    {
        HttpClient client = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = true,
        });
        using HttpResponseMessage login = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = "Strong Password 123", persistent = false });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private async Task<string> IssueAntiforgeryTokenAsync(HttpClient client)
    {
        using HttpResponseMessage response = await client.GetAsync("/api/v1/auth/antiforgery");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
        return body!.Token;
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body, HttpClient? client = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await (client ?? Client).SendAsync(request);
    }

    private async Task<HttpResponseMessage> PatchJsonAsync(string path, string token, object body, HttpClient? client = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await (client ?? Client).SendAsync(request);
    }

    private async Task<HttpResponseMessage> DeleteAsync(string path, string token, HttpClient? client = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return await (client ?? Client).SendAsync(request);
    }

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);
}
