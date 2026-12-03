using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Workspaces;

[Collection("Postgres")]
[Trait("Category", "WorkspaceAccessControl")]
public sealed class WorkspaceAccessControlTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Custom_role_and_grants_change_effective_permissions()
    {
        await RegisterLoginAsync("acl-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateWorkspaceAsync(ownerToken, "ACL Team");
        Guid workspaceId = IdOf(created.Headers.Location!);

        using HttpClient member = await RegisterLoginClientAsync("acl-member@example.com");
        Guid memberId = await UserIdAsync("acl-member@example.com");
        await SeedMembershipAsync(workspaceId, memberId, "Member");
        string memberToken = await IssueAntiforgeryTokenAsync(member);

        // Baseline: a plain Member cannot manage the organization.
        using HttpResponseMessage before = await member.GetAsync($"/api/v1/workspaces/{workspaceId}/me");
        string beforeJson = await before.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("OrganizationManage", beforeJson);

        // Owner defines a custom role granting organization management.
        using HttpRequestMessage createRole = Post($"/api/v1/workspaces/{workspaceId}/roles", ownerToken);
        createRole.Content = JsonContent.Create(new
        {
            name = "Curator",
            description = "Curates categories and tags",
            permissions = new[] { "OrganizationManage", "ReportsView" }
        });
        using HttpResponseMessage roleResponse = await Client.SendAsync(createRole);
        Assert.Equal(HttpStatusCode.Created, roleResponse.StatusCode);
        Guid roleId = IdOf(roleResponse.Headers.Location!);

        using HttpResponseMessage roles = await Client.GetAsync($"/api/v1/workspaces/{workspaceId}/roles");
        Assert.Equal(HttpStatusCode.OK, roles.StatusCode);
        string rolesJson = await roles.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Curator", rolesJson);
        Assert.Contains("Owner", rolesJson);

        // Assign the custom role to the member.
        using HttpRequestMessage assign = new(HttpMethod.Put, $"/api/v1/workspaces/{workspaceId}/members/{memberId}/role");
        assign.Headers.Add("X-XSRF-TOKEN", ownerToken);
        assign.Content = JsonContent.Create(new { role = "Member", customRoleId = roleId });
        using HttpResponseMessage assigned = await Client.SendAsync(assign);
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);

        using HttpResponseMessage afterRole = await member.GetAsync($"/api/v1/workspaces/{workspaceId}/me");
        string afterRoleJson = await afterRole.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("OrganizationManage", afterRoleJson);
        Assert.Contains($"\"customRoleId\":\"{roleId}\"", afterRoleJson);

        // A per-member Deny removes a permission the role would otherwise give.
        using HttpRequestMessage grants = new(HttpMethod.Put, $"/api/v1/workspaces/{workspaceId}/members/{memberId}/grants");
        grants.Headers.Add("X-XSRF-TOKEN", ownerToken);
        grants.Content = JsonContent.Create(new
        {
            grants = new[] { new { permission = "TodoView", effect = "Deny" } }
        });
        using HttpResponseMessage granted = await Client.SendAsync(grants);
        Assert.Equal(HttpStatusCode.OK, granted.StatusCode);

        using HttpResponseMessage afterDeny = await member.GetAsync($"/api/v1/workspaces/{workspaceId}/me");
        var afterDenyBody = await afterDeny.Content.ReadFromJsonAsync<AccessResponse>(TestContext.Current.CancellationToken);
        Assert.NotNull(afterDenyBody);
        Assert.DoesNotContain("TodoView", afterDenyBody!.Permissions);
        Assert.Contains("OrganizationManage", afterDenyBody.Permissions);
        Assert.Contains(afterDenyBody.Grants, grant => grant.Permission == "TodoView" && grant.Effect == "Deny");

        // The member's effective permissions endpoint agrees.
        using HttpResponseMessage memberPerms = await Client.GetAsync($"/api/v1/workspaces/{workspaceId}/members/{memberId}/permissions");
        Assert.Equal(HttpStatusCode.OK, memberPerms.StatusCode);
        string permsJson = await memberPerms.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("OrganizationManage", permsJson);
        Assert.Contains("\"permission\":\"TodoView\",\"effect\":\"Deny\"", permsJson);

        member.Dispose();
    }

    [Fact]
    public async Task Escalation_and_role_in_use_are_blocked()
    {
        await RegisterLoginAsync("esc-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateWorkspaceAsync(ownerToken, "Escalation Team");
        Guid workspaceId = IdOf(created.Headers.Location!);

        using HttpClient admin = await RegisterLoginClientAsync("esc-admin@example.com");
        Guid adminId = await UserIdAsync("esc-admin@example.com");
        await SeedMembershipAsync(workspaceId, adminId, "Admin");
        string adminToken = await IssueAntiforgeryTokenAsync(admin);

        // An Admin does not hold WorkspaceDelete, so cannot mint a role that grants it.
        using HttpRequestMessage escalateRole = Post($"/api/v1/workspaces/{workspaceId}/roles", adminToken);
        escalateRole.Content = JsonContent.Create(new
        {
            name = "Sneaky",
            description = (string?)null,
            permissions = new[] { "WorkspaceDelete" }
        });
        using HttpResponseMessage escalatedRole = await admin.SendAsync(escalateRole);
        Assert.Equal(HttpStatusCode.Forbidden, escalatedRole.StatusCode);
        var problem = await escalatedRole.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("permission_escalation", problem!.Code);

        // The same guard applies to grants.
        using HttpRequestMessage escalateGrant = new(HttpMethod.Put, $"/api/v1/workspaces/{workspaceId}/members/{adminId}/grants");
        escalateGrant.Headers.Add("X-XSRF-TOKEN", adminToken);
        escalateGrant.Content = JsonContent.Create(new
        {
            grants = new[] { new { permission = "WorkspaceDelete", effect = "Grant" } }
        });
        using HttpResponseMessage escalatedGrant = await admin.SendAsync(escalateGrant);
        Assert.Equal(HttpStatusCode.Forbidden, escalatedGrant.StatusCode);

        // Owner creates a role and assigns it, then cannot delete it while assigned.
        using HttpRequestMessage createRole = Post($"/api/v1/workspaces/{workspaceId}/roles", ownerToken);
        createRole.Content = JsonContent.Create(new
        {
            name = "Reviewer",
            description = (string?)null,
            permissions = new[] { "ReportsView" }
        });
        using HttpResponseMessage roleResponse = await Client.SendAsync(createRole);
        Guid roleId = IdOf(roleResponse.Headers.Location!);

        using HttpRequestMessage assign = new(HttpMethod.Put, $"/api/v1/workspaces/{workspaceId}/members/{adminId}/role");
        assign.Headers.Add("X-XSRF-TOKEN", ownerToken);
        assign.Content = JsonContent.Create(new { role = "Member", customRoleId = roleId });
        using HttpResponseMessage assigned = await Client.SendAsync(assign);
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);

        using HttpRequestMessage deleteInUse = new(HttpMethod.Delete, $"/api/v1/workspaces/{workspaceId}/roles/{roleId}");
        deleteInUse.Headers.Add("X-XSRF-TOKEN", ownerToken);
        using HttpResponseMessage inUse = await Client.SendAsync(deleteInUse);
        Assert.Equal(HttpStatusCode.Conflict, inUse.StatusCode);
        var inUseProblem = await inUse.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("role_in_use", inUseProblem!.Code);

        // Reassign the member away from the role, then deletion succeeds.
        using HttpRequestMessage unassign = new(HttpMethod.Put, $"/api/v1/workspaces/{workspaceId}/members/{adminId}/role");
        unassign.Headers.Add("X-XSRF-TOKEN", ownerToken);
        unassign.Content = JsonContent.Create(new { role = "Member", customRoleId = (Guid?)null });
        using HttpResponseMessage unassigned = await Client.SendAsync(unassign);
        Assert.Equal(HttpStatusCode.OK, unassigned.StatusCode);

        using HttpRequestMessage deleteAgain = new(HttpMethod.Delete, $"/api/v1/workspaces/{workspaceId}/roles/{roleId}");
        deleteAgain.Headers.Add("X-XSRF-TOKEN", ownerToken);
        using HttpResponseMessage deleted = await Client.SendAsync(deleteAgain);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        admin.Dispose();
    }

    private async Task<HttpResponseMessage> CreateWorkspaceAsync(string token, string name)
    {
        using HttpRequestMessage request = Post("/api/v1/workspaces", token);
        request.Content = JsonContent.Create(new { name, description = (string?)null });
        return await Client.SendAsync(request);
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
    private sealed record AccessResponse(string Role, Guid? CustomRoleId, string[] Permissions, GrantDto[] Grants);
    private sealed record GrantDto(string Permission, string Effect);
}
