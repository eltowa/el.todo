using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Identity;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Integration.Features.Admin;

/// <summary>Covers the authorization branches of the admin routes.</summary>
[Collection("Postgres")]
[Trait("Category", "Admin")]
public sealed class AdminErrorTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Unauthenticated_requests_are_rejected()
    {
        using HttpClient anon = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false,
        });

        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/admin/audit-events")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/admin/email-deliveries")).StatusCode);
    }

    [Fact]
    public async Task Standard_user_is_forbidden_on_every_admin_route()
    {
        Guid userId = await RegisterLoginAsync("admin-err-standard@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await Client.GetAsync("/api/v1/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Client.GetAsync($"/api/v1/admin/users/{userId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Client.GetAsync("/api/v1/admin/audit-events")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Client.GetAsync("/api/v1/admin/email-deliveries")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync($"/api/v1/admin/users/{userId}/disable", token, new { reason = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync($"/api/v1/admin/users/{userId}/reactivate", token, new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync($"/api/v1/admin/users/{userId}/roles", token, new { roles = new[] { "StandardUser" } })).StatusCode);
    }

    [Fact]
    public async Task Platform_admin_without_mfa_is_forbidden_on_write_routes()
    {
        string email = "admin-err-platform@example.com";
        Guid userId = await RegisterAsync(email);
        await AddRoleAsync(userId, "PlatformAdministrator");
        await LoginAsync(email);
        string token = await IssueAntiforgeryTokenAsync();

        // Support reads succeed; MFA-gated writes are forbidden without an amr=mfa claim.
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/v1/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/api/v1/admin/users/{userId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync($"/api/v1/admin/users/{userId}/disable", token, new { reason = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync($"/api/v1/admin/users/{userId}/reactivate", token, new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync($"/api/v1/admin/users/{userId}/roles", token, new { roles = new[] { "StandardUser" } })).StatusCode);
    }

    [Fact]
    public async Task Unknown_user_details_are_not_found()
    {
        string email = "admin-err-404@example.com";
        Guid userId = await RegisterAsync(email);
        await AddRoleAsync(userId, "PlatformAdministrator");
        await LoginAsync(email);

        using HttpResponseMessage response = await Client.GetAsync($"/api/v1/admin/users/{Guid.CreateVersion7()}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private async Task<Guid> RegisterAsync(string email)
    {
        using HttpResponseMessage registered = await Client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = "Strong Password 123", displayName = "Admin" });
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
        if (!await roles.RoleExistsAsync(role))
            await roles.CreateAsync(new IdentityRole<Guid>(role));
        UserManager<TodoIdentityUser> users = scope.ServiceProvider.GetRequiredService<UserManager<TodoIdentityUser>>();
        TodoIdentityUser user = (await users.FindByIdAsync(userId.ToString()))!;
        await users.AddToRoleAsync(user, role);
    }

    private async Task<HttpResponseMessage> PostAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PutAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private sealed record RegisterResponse(Guid UserId);
}
