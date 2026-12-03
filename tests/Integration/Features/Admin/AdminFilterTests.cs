using System.Net;
using System.Net.Http.Json;

using Api.Domain.Notifications;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Integration.Features.Admin;

/// <summary>Covers the admin query filters, masking and workspace-audit branches.</summary>
[Collection("Postgres")]
[Trait("Category", "Admin")]
public sealed class AdminFilterTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Audit_and_email_delivery_filters_cover_all_parameters()
    {
        string email = "admin-filter@example.com";
        Guid userId = await RegisterAsync(email);
        await AddRoleAsync(userId, "SupportAdministrator");
        await LoginAsync(email);

        DateTimeOffset now = Factory.TimeProvider.UtcNow;
        await using (AppDbContext db = DbFixture.CreateContext())
        {
            // A short address exercises the masking fallback.
            db.EmailDeliveries.Add(EmailDelivery.Create(
                null, null, "short", "CoverageTemplate", "en", "Coverage", null, now, now));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync(
            $"/api/v1/admin/audit-events?type=LoginSucceeded&actorUserId={userId}&subjectUserId={userId}&from=2020-01-01T00:00:00Z&to=2030-01-01T00:00:00Z&page=1&pageSize=5")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync(
            "/api/v1/admin/audit-events?type=AccountRegistered&page=1&pageSize=5")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync(
            "/api/v1/admin/email-deliveries?status=Sent&templateKey=EmailConfirmation&page=1&pageSize=5")).StatusCode);
        // An unknown status value leaves the filter unapplied.
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync(
            "/api/v1/admin/email-deliveries?status=NotAStatus&templateKey=CoverageTemplate")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync(
            $"/api/v1/admin/users?q=admin-filter&status=Active&role=SupportAdministrator&page=1&pageSize=5")).StatusCode);
    }

    [Fact]
    public async Task Workspace_audit_filters_and_permissions()
    {
        await RegisterLoginAsync("admin-audit-filter@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Audit Filter WS", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);

        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync(
            $"/api/v1/workspaces/{workspaceId}/audit-events?type=WorkspaceCreated&page=1&pageSize=5")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync(
            $"/api/v1/workspaces/{workspaceId}/audit-events?page=1&pageSize=5")).StatusCode);

        // A non-member cannot read the audit log.
        using HttpClient outsider = await RegisterLoginClientAsync("admin-audit-outsider@example.com");
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/v1/workspaces/{workspaceId}/audit-events")).StatusCode);
        outsider.Dispose();

        // An unknown workspace is not found.
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync(
            $"/api/v1/workspaces/{Guid.CreateVersion7()}/audit-events")).StatusCode);
    }

    private async Task<Guid> RegisterAsync(string email)
    {
        using HttpResponseMessage registered = await Client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = "Strong Password 123", displayName = "Admin Filter" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        string token = Factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await Client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = registration!.UserId, token });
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

    private async Task<HttpClient> RegisterLoginClientAsync(string email)
    {
        HttpClient client = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = true,
        });
        using HttpResponseMessage registered = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = "Strong Password 123", displayName = "Outsider" });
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
