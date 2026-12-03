using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Organization;

/// <summary>Covers the scope, permission and validation branches of organization data.</summary>
[Collection("Postgres")]
[Trait("Category", "Organization")]
public sealed class OrganizationErrorTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Unauthenticated_requests_are_rejected()
    {
        using HttpClient anon = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false,
        });

        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/categories")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/tags")).StatusCode);
    }

    [Fact]
    public async Task Personal_category_validation_and_conflicts()
    {
        await RegisterLoginAsync("org-err-personal@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync("/api/v1/categories", token, new { name = "", workspaceId = (Guid?)null, color = (string?)null })).StatusCode);

        using HttpResponseMessage created = await PostJsonAsync("/api/v1/categories", token, new { name = "Work", workspaceId = (Guid?)null, color = (string?)null });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Guid categoryId = IdOf(created.Headers.Location!);

        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync("/api/v1/categories", token, new { name = "work", workspaceId = (Guid?)null, color = (string?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PatchJsonAsync($"/api/v1/categories/{Guid.CreateVersion7()}", token, new { name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync($"/api/v1/categories/{Guid.CreateVersion7()}", token)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/categories/{categoryId}", token)).StatusCode);
    }

    [Fact]
    public async Task Workspace_scope_requires_membership_and_permission()
    {
        await RegisterLoginAsync("org-err-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", ownerToken, new { name = "Org WS", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);

        using HttpClient guest = await RegisterLoginClientAsync("org-err-guest@example.com");
        Guid guestId = await UserIdAsync("org-err-guest@example.com");
        await SeedMembershipAsync(workspaceId, guestId, "Guest");
        string guestToken = await IssueAntiforgeryTokenAsync(guest);

        // A guest cannot manage workspace organization data.
        Assert.Equal(HttpStatusCode.Forbidden, (await PostJsonAsync("/api/v1/categories", guestToken, new { name = "Nope", workspaceId, color = (string?)null }, guest)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostJsonAsync("/api/v1/tags", guestToken, new { name = "Nope", workspaceId, color = (string?)null }, guest)).StatusCode);

        // An unknown workspace is not found.
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync("/api/v1/categories", ownerToken, new { name = "X", workspaceId = Guid.CreateVersion7(), color = (string?)null })).StatusCode);

        guest.Dispose();
    }

    [Fact]
    public async Task Tags_validation_and_conflicts()
    {
        await RegisterLoginAsync("org-err-tags@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync("/api/v1/tags", token, new { name = "", workspaceId = (Guid?)null, color = (string?)null })).StatusCode);

        using HttpResponseMessage created = await PostJsonAsync("/api/v1/tags", token, new { name = "Urgent", workspaceId = (Guid?)null, color = (string?)null });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Guid tagId = IdOf(created.Headers.Location!);

        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync("/api/v1/tags", token, new { name = "urgent", workspaceId = (Guid?)null, color = (string?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PatchJsonAsync($"/api/v1/tags/{Guid.CreateVersion7()}", token, new { name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync($"/api/v1/tags/{Guid.CreateVersion7()}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/tags/{tagId}", token)).StatusCode);
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body, HttpClient? client = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await (client ?? Client).SendAsync(request);
    }

    private async Task<HttpResponseMessage> PatchJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, path);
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
