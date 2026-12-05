using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;

using Api.Domain.Identity;
using Api.Infrastructure.Identity;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Integration.Features.Admin;

[Collection("Postgres")]
[Trait("Category", "Admin")]
public sealed class AdminPermissionTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Standard_user_cannot_read_the_permission_catalogue()
    {
        await RegisterLoginAsync("permissions-standard@example.com");

        using HttpResponseMessage response = await Client.GetAsync("/api/v1/admin/permissions");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Permission_claims_can_be_assigned_to_a_role_and_a_user()
    {
        string adminEmail = "permissions-admin@example.com";
        Guid adminId = await RegisterAsync(adminEmail);
        await AddClaimAsync(adminId, PermissionNames.PlatformPermissionsManage);
        await AddClaimAsync(adminId, PermissionNames.PlatformPermissionsView);
        await LoginAsync(adminEmail);

        Guid memberId = await RegisterAsync("permissions-member@example.com");
        await CreateRoleAsync("Reviewer");
        await AddRoleAsync(memberId, "Reviewer");

        using HttpResponseMessage definitions = await Client.GetAsync("/api/v1/admin/permissions");
        Assert.Equal(HttpStatusCode.OK, definitions.StatusCode);
        Assert.Contains(
            PermissionNames.WorkspaceReportsView,
            await definitions.Content.ReadAsStringAsync(TestContext.Current.CancellationToken),
            StringComparison.Ordinal);

        using HttpResponseMessage assignedRole = await Client.PutAsJsonAsync(
            "/api/v1/admin/roles/Reviewer/permissions",
            new { permissions = new[] { PermissionNames.WorkspaceReportsView } });
        Assert.Equal(HttpStatusCode.OK, assignedRole.StatusCode);
        RolePermissionResponse? role = await assignedRole.Content.ReadFromJsonAsync<RolePermissionResponse>();
        Assert.NotNull(role);
        Assert.Contains(PermissionNames.WorkspaceReportsView, role!.Permissions);

        using HttpResponseMessage member = await Client.GetAsync(
            $"/api/v1/admin/users/{memberId}/permissions");
        Assert.Equal(HttpStatusCode.OK, member.StatusCode);
        UserPermissionResponse? effective = await member.Content.ReadFromJsonAsync<UserPermissionResponse>();
        Assert.NotNull(effective);
        Assert.Contains("Reviewer", effective!.Roles);
        Assert.Contains(PermissionNames.WorkspaceReportsView, effective.EffectivePermissions);

        using HttpResponseMessage assignedUser = await Client.PutAsJsonAsync(
            $"/api/v1/admin/users/{memberId}/permissions",
            new { permissions = new[] { PermissionNames.WorkspaceTodosView } });
        Assert.Equal(HttpStatusCode.OK, assignedUser.StatusCode);
        UserPermissionResponse? direct = await assignedUser.Content.ReadFromJsonAsync<UserPermissionResponse>();
        Assert.NotNull(direct);
        Assert.Contains(PermissionNames.WorkspaceTodosView, direct!.DirectPermissions);
        Assert.Contains(PermissionNames.WorkspaceReportsView, direct.EffectivePermissions);
        Assert.Contains(PermissionNames.WorkspaceTodosView, direct.EffectivePermissions);

        using HttpResponseMessage cleared = await Client.PutAsJsonAsync(
            $"/api/v1/admin/users/{memberId}/permissions",
            new { permissions = Array.Empty<string>() });
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        UserPermissionResponse? after = await cleared.Content.ReadFromJsonAsync<UserPermissionResponse>();
        Assert.NotNull(after);
        Assert.Empty(after!.DirectPermissions);
        Assert.DoesNotContain(PermissionNames.WorkspaceTodosView, after.EffectivePermissions);
        Assert.Contains(PermissionNames.WorkspaceReportsView, after.EffectivePermissions);
    }

    [Fact]
    public async Task Unknown_permission_claim_is_rejected()
    {
        string adminEmail = "permissions-invalid@example.com";
        Guid adminId = await RegisterAsync(adminEmail);
        await AddClaimAsync(adminId, PermissionNames.PlatformPermissionsManage);
        await LoginAsync(adminEmail);

        await CreateRoleAsync("InvalidTarget");

        using HttpResponseMessage response = await Client.PutAsJsonAsync(
            "/api/v1/admin/roles/InvalidTarget/permissions",
            new { permissions = new[] { "not.a.permission" } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<Guid> RegisterAsync(string email)
    {
        using HttpResponseMessage registered = await Client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = "Strong Password 123", displayName = "Permissions" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        Assert.NotNull(registration);

        string token = Factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await Client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = registration!.UserId, token });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        return registration.UserId;
    }

    private async Task AddClaimAsync(Guid userId, string permission)
    {
        using IServiceScope scope = Factory.Services.CreateScope();
        UserManager<TodoIdentityUser> users = scope.ServiceProvider.GetRequiredService<UserManager<TodoIdentityUser>>();
        TodoIdentityUser user = (await users.FindByIdAsync(userId.ToString()))!;
        IdentityResult result = await users.AddClaimAsync(
            user,
            new Claim(PermissionDefinition.ClaimType, permission));
        Assert.True(result.Succeeded);
    }

    private async Task CreateRoleAsync(string role)
    {
        using IServiceScope scope = Factory.Services.CreateScope();
        RoleManager<IdentityRole<Guid>> roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        if (!await roles.RoleExistsAsync(role))
        {
            IdentityResult result = await roles.CreateAsync(new IdentityRole<Guid>(role));
            Assert.True(result.Succeeded);
        }
    }

    private async Task AddRoleAsync(Guid userId, string role)
    {
        using IServiceScope scope = Factory.Services.CreateScope();
        UserManager<TodoIdentityUser> users = scope.ServiceProvider.GetRequiredService<UserManager<TodoIdentityUser>>();
        TodoIdentityUser user = (await users.FindByIdAsync(userId.ToString()))!;
        IdentityResult result = await users.AddToRoleAsync(user, role);
        Assert.True(result.Succeeded);
    }

    private sealed record RegisterResponse(Guid UserId);
    private sealed record RolePermissionResponse(string Role, string[] Permissions);
    private sealed record UserPermissionResponse(
        Guid UserId,
        string[] Roles,
        string[] DirectPermissions,
        string[] EffectivePermissions);
}
