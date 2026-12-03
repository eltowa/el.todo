using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Identity;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Integration.Features.Admin;

/// <summary>Covers the admin read/query branches reachable without an MFA session.</summary>
[Collection("Postgres")]
[Trait("Category", "Admin")]
public sealed class AdminReadTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Support_reads_cover_query_branches()
    {
        string email = "admin-read@example.com";
        Guid userId = await RegisterAsync(email);
        await AddRoleAsync(userId, "PlatformAdministrator");
        await LoginAsync(email);

        // User search with filters and pagination.
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/v1/admin/users?q=admin-read&status=Active&page=1&pageSize=10")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/v1/admin/users?status=Disabled")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/api/v1/admin/users/{userId}")).StatusCode);

        // Audit + email filters.
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/v1/admin/audit-events?eventType=LoginSucceeded&page=1&pageSize=5")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/v1/admin/email-deliveries?status=Sent&templateKey=WorkspaceInvitation")).StatusCode);

        // Workspace audit for an unknown workspace is empty or not found.
        using HttpResponseMessage workspaceAudit = await Client.GetAsync($"/api/v1/workspaces/{Guid.CreateVersion7()}/audit-events");
        Assert.True(workspaceAudit.StatusCode is HttpStatusCode.OK or HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Workspace_audit_is_readable_by_the_owner()
    {
        await RegisterLoginAsync("admin-audit-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Audit WS", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);

        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/api/v1/workspaces/{workspaceId}/audit-events")).StatusCode);
    }

    private async Task<Guid> RegisterAsync(string email)
    {
        using HttpResponseMessage registered = await Client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = "Strong Password 123", displayName = "Admin" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        string token = Factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await Client.PostAsJsonAsync("/api/v1/auth/confirm-email", new { userId = registration!.UserId, token });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        return registration.UserId;
    }

    private async Task AddRoleAsync(Guid userId, string role)
    {
        using IServiceScope scope = Factory.Services.CreateScope();
        RoleManager<IdentityRole<Guid>> roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole<Guid>(role));
        UserManager<TodoIdentityUser> users = scope.ServiceProvider.GetRequiredService<UserManager<TodoIdentityUser>>();
        TodoIdentityUser user = (await users.FindByIdAsync(userId.ToString()))!;
        await users.AddToRoleAsync(user, role);
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record RegisterResponse(Guid UserId);
}
