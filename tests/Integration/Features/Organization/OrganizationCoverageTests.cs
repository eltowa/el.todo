using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Organization;

/// <summary>Covers organization scope, ownership and malformed-ETag branches.</summary>
[Collection("Postgres")]
[Trait("Category", "Organization")]
public sealed class OrganizationCoverageTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Null_names_and_unknown_scopes_are_rejected()
    {
        await RegisterLoginAsync("org-cov-null@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(
            "/api/v1/categories", token, new { name = (string?)null, workspaceId = (Guid?)null, color = (string?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(
            "/api/v1/tags", token, new { name = (string?)null, workspaceId = (Guid?)null, color = (string?)null })).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync(
            $"/api/v1/categories?workspaceId={Guid.CreateVersion7()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync(
            $"/api/v1/tags?workspaceId={Guid.CreateVersion7()}")).StatusCode);
    }

    [Fact]
    public async Task Malformed_etags_are_concurrency_conflicts()
    {
        await RegisterLoginAsync("org-cov-etag@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        Guid categoryId = IdOf((await PostJsonAsync(
            "/api/v1/categories", token, new { name = "Etag cat", workspaceId = (Guid?)null, color = (string?)null })).Headers.Location!);
        Guid tagId = IdOf((await PostJsonAsync(
            "/api/v1/tags", token, new { name = "Etag tag", workspaceId = (Guid?)null, color = (string?)null })).Headers.Location!);

        Assert.Equal(HttpStatusCode.Conflict, (await PatchWithEtagAsync(
            $"/api/v1/categories/{categoryId}", token, "garbage", new { name = "x", color = (string?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PatchWithEtagAsync(
            $"/api/v1/tags/{tagId}", token, "garbage", new { name = "x", color = (string?)null })).StatusCode);
    }

    [Fact]
    public async Task Personal_resources_are_hidden_from_other_users()
    {
        await RegisterLoginAsync("org-cov-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid categoryId = IdOf((await PostJsonAsync(
            "/api/v1/categories", token, new { name = "Private cat", workspaceId = (Guid?)null, color = (string?)null })).Headers.Location!);
        Guid tagId = IdOf((await PostJsonAsync(
            "/api/v1/tags", token, new { name = "Private tag", workspaceId = (Guid?)null, color = (string?)null })).Headers.Location!);
        string categoryEtag = await EtagFromListAsync("/api/v1/categories", categoryId);
        string tagEtag = await EtagFromListAsync("/api/v1/tags", tagId);

        using HttpClient other = await RegisterLoginClientAsync("org-cov-other@example.com");
        string otherToken = await IssueAntiforgeryTokenAsync(other);
        Assert.Equal(HttpStatusCode.NotFound, (await PatchWithEtagAsync(
            $"/api/v1/categories/{categoryId}", otherToken, categoryEtag, new { name = "hijack", color = (string?)null }, other)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PatchWithEtagAsync(
            $"/api/v1/tags/{tagId}", otherToken, tagEtag, new { name = "hijack", color = (string?)null }, other)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync(
            $"/api/v1/categories/{categoryId}", otherToken, other)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync(
            $"/api/v1/tags/{tagId}", otherToken, other)).StatusCode);
        other.Dispose();
    }

    [Fact]
    public async Task Workspace_resources_require_membership_and_permission()
    {
        await RegisterLoginAsync("org-cov-ws@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = IdOf((await PostJsonAsync(
            "/api/v1/workspaces", token, new { name = "Org Cov WS", description = (string?)null })).Headers.Location!);
        Guid categoryId = IdOf((await PostJsonAsync(
            "/api/v1/categories", token, new { name = "Team cat", workspaceId, color = (string?)null })).Headers.Location!);
        Guid tagId = IdOf((await PostJsonAsync(
            "/api/v1/tags", token, new { name = "Team tag", workspaceId, color = (string?)null })).Headers.Location!);
        string categoryEtag = await EtagFromListAsync($"/api/v1/categories?workspaceId={workspaceId}", categoryId);
        string tagEtag = await EtagFromListAsync($"/api/v1/tags?workspaceId={workspaceId}", tagId);

        // A non-member sees not found.
        using HttpClient outsider = await RegisterLoginClientAsync("org-cov-ws-out@example.com");
        string outsiderToken = await IssueAntiforgeryTokenAsync(outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await PatchWithEtagAsync(
            $"/api/v1/categories/{categoryId}", outsiderToken, categoryEtag, new { name = "x", color = (string?)null }, outsider)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PatchWithEtagAsync(
            $"/api/v1/tags/{tagId}", outsiderToken, tagEtag, new { name = "x", color = (string?)null }, outsider)).StatusCode);
        outsider.Dispose();

        // A guest member lacks OrganizationManage.
        Guid guestId = await SeedMemberAsync(workspaceId, "org-cov-ws-guest@example.com", "Guest");
        using HttpClient guest = await LoginClientAsync("org-cov-ws-guest@example.com");
        string guestToken = await IssueAntiforgeryTokenAsync(guest);
        Assert.Equal(HttpStatusCode.Forbidden, (await PatchWithEtagAsync(
            $"/api/v1/categories/{categoryId}", guestToken, categoryEtag, new { name = "x", color = (string?)null }, guest)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PatchWithEtagAsync(
            $"/api/v1/tags/{tagId}", guestToken, tagEtag, new { name = "x", color = (string?)null }, guest)).StatusCode);
        _ = guestId;

        // Tag deletion is idempotent.
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/tags/{tagId}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/tags/{tagId}", token)).StatusCode);
    }

    private async Task<string> EtagFromListAsync(string path, Guid id)
    {
        using HttpResponseMessage response = await Client.GetAsync(path);
        var page = await response.Content.ReadFromJsonAsync<OrgPage>();
        return $"W/\"{page!.Items.First(item => item.Id == id).Version}\"";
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

    private async Task<HttpClient> RegisterLoginClientAsync(string email)
    {
        HttpClient client = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = true,
        });
        using HttpResponseMessage registered = await client.PostAsJsonAsync(
            "/api/v1/auth/register", new { email, password = "Strong Password 123", displayName = "Outsider" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        string confirm = Factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await client.PostAsJsonAsync(
            "/api/v1/auth/confirm-email", new { userId = registration!.UserId, token = confirm });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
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

    private async Task<HttpResponseMessage> PatchWithEtagAsync(string path, string token, string etag, object body, HttpClient? client = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Headers.TryAddWithoutValidation("If-Match", etag);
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

    private sealed record OrgItem(Guid Id, uint Version);
    private sealed record OrgPage(IReadOnlyList<OrgItem> Items);
}
