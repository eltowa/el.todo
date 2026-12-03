using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Workspaces;

/// <summary>Covers the member role-assignment and grant error branches.</summary>
[Collection("Postgres")]
[Trait("Category", "WorkspaceAccessControl")]
public sealed class MemberPermissionErrorTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Assign_role_error_branches()
    {
        Guid ownerId = await RegisterLoginAsync("perm-err-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid memberId = await SeedMemberAsync(workspaceId, "perm-err-member@example.com", "Member");

        // Cannot change your own role.
        Assert.Equal(HttpStatusCode.Conflict, (await PutJsonAsync($"/api/v1/workspaces/{workspaceId}/members/{ownerId}/role", token, new { role = "Member", customRoleId = (Guid?)null })).StatusCode);
        // Invalid role.
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync($"/api/v1/workspaces/{workspaceId}/members/{memberId}/role", token, new { role = "Wizard", customRoleId = (Guid?)null })).StatusCode);
        // Owner role is not assignable.
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync($"/api/v1/workspaces/{workspaceId}/members/{memberId}/role", token, new { role = "Owner", customRoleId = (Guid?)null })).StatusCode);
        // Unknown custom role.
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync($"/api/v1/workspaces/{workspaceId}/members/{memberId}/role", token, new { role = "Member", customRoleId = Guid.CreateVersion7() })).StatusCode);
        // Unknown member.
        Assert.Equal(HttpStatusCode.NotFound, (await PutJsonAsync($"/api/v1/workspaces/{workspaceId}/members/{Guid.CreateVersion7()}/role", token, new { role = "Member", customRoleId = (Guid?)null })).StatusCode);

        // Valid assignment.
        Assert.Equal(HttpStatusCode.OK, (await PutJsonAsync($"/api/v1/workspaces/{workspaceId}/members/{memberId}/role", token, new { role = "Admin", customRoleId = (Guid?)null })).StatusCode);
    }

    [Fact]
    public async Task Replace_grants_error_branches()
    {
        Guid ownerId = await RegisterLoginAsync("grant-err-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        Guid memberId = await SeedMemberAsync(workspaceId, "grant-err-member@example.com", "Member");

        // The owner's permissions cannot be overridden.
        Assert.Equal(HttpStatusCode.Conflict, (await PutJsonAsync($"/api/v1/workspaces/{workspaceId}/members/{ownerId}/grants", token, new { grants = Array.Empty<object>() })).StatusCode);
        // Unknown permission.
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync($"/api/v1/workspaces/{workspaceId}/members/{memberId}/grants", token, new { grants = new[] { new { permission = "Nope", effect = "Grant" } } })).StatusCode);
        // Invalid effect.
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync($"/api/v1/workspaces/{workspaceId}/members/{memberId}/grants", token, new { grants = new[] { new { permission = "ReportsView", effect = "Maybe" } } })).StatusCode);
        // Duplicate permission.
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync($"/api/v1/workspaces/{workspaceId}/members/{memberId}/grants", token, new { grants = new[] { new { permission = "ReportsView", effect = "Grant" }, new { permission = "ReportsView", effect = "Deny" } } })).StatusCode);
        // Unknown member.
        Assert.Equal(HttpStatusCode.NotFound, (await PutJsonAsync($"/api/v1/workspaces/{workspaceId}/members/{Guid.CreateVersion7()}/grants", token, new { grants = Array.Empty<object>() })).StatusCode);
        // Valid grants.
        Assert.Equal(HttpStatusCode.OK, (await PutJsonAsync($"/api/v1/workspaces/{workspaceId}/members/{memberId}/grants", token, new { grants = new[] { new { permission = "ReportsView", effect = "Grant" } } })).StatusCode);
    }

    [Fact]
    public async Task Role_update_name_conflict()
    {
        await RegisterLoginAsync("role-name-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);

        using HttpResponseMessage first = await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/roles", token, new { name = "Alpha", permissions = new[] { "ReportsView" } });
        Guid firstId = IdOf(first.Headers.Location!);
        using HttpResponseMessage second = await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/roles", token, new { name = "Beta", permissions = new[] { "ReportsView" } });
        Guid secondId = IdOf(second.Headers.Location!);

        Assert.Equal(HttpStatusCode.Conflict, (await PatchJsonAsync($"/api/v1/workspaces/{workspaceId}/roles/{secondId}", token, new { name = "Alpha", permissions = new[] { "ReportsView" } })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync($"/api/v1/workspaces/{workspaceId}/roles/{firstId}", token, new { name = "Alpha", permissions = new[] { "ReportsView", "ReportsMembers" } })).StatusCode);
    }

    private async Task<Guid> CreateWorkspaceAsync(string token)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Perm WS", description = (string?)null });
        return IdOf(response.Headers.Location!);
    }

    private async Task<Guid> SeedMemberAsync(Guid workspaceId, string email, string role)
    {
        Guid userId = await UserIdAsync(email);
        if (userId == Guid.Empty)
        {
            using HttpResponseMessage registered = await Client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = "Strong Password 123", displayName = "Member" });
            var body = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
            userId = body!.UserId;
        }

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
        return await db.Users.AsNoTracking().Where(user => user.Email == email).Select(user => user.Id).FirstOrDefaultAsync(TestContext.Current.CancellationToken);
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PutJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PatchJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record RegisterResponse(Guid UserId);
}
