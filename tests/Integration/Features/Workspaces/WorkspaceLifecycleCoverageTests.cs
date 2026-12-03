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

/// <summary>Covers workspace update, archive, delete and transfer permission branches.</summary>
[Collection("Postgres")]
[Trait("Category", "Workspaces")]
public sealed class WorkspaceLifecycleCoverageTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Update_permission_and_etag_branches()
    {
        await RegisterLoginAsync("wlc-up-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        (Guid workspaceId, string etag) = await CreateWorkspaceAsync(token, "WLC Update", "original");

        Guid memberId = await SeedMemberAsync(workspaceId, "wlc-up-member@example.com", "Member");
        Guid guestId = await SeedMemberAsync(workspaceId, "wlc-up-guest@example.com", "Guest");

        // Non-members get not found.
        using HttpClient outsider = await RegisterLoginClientAsync("wlc-up-outsider@example.com");
        string outsiderToken = await IssueAntiforgeryTokenAsync(outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await PatchAsync(
            $"/api/v1/workspaces/{workspaceId}", etag, new { name = "nope" }, outsider, outsiderToken)).StatusCode);
        outsider.Dispose();

        // A plain member cannot update the workspace.
        using HttpClient member = await LoginClientAsync("wlc-up-member@example.com");
        string memberToken = await IssueAntiforgeryTokenAsync(member);
        Assert.Equal(HttpStatusCode.Forbidden, (await PatchAsync(
            $"/api/v1/workspaces/{workspaceId}", etag, new { name = "nope" }, member, memberToken)).StatusCode);

        // A malformed ETag is a concurrency conflict.
        Assert.Equal(HttpStatusCode.Conflict, (await PatchAsync(
            $"/api/v1/workspaces/{workspaceId}", "garbage", new { name = "nope" })).StatusCode);

        // Name-only update keeps the existing description.
        using HttpResponseMessage renamed = await PatchAsync(
            $"/api/v1/workspaces/{workspaceId}", etag, new { name = "WLC Renamed" });
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        string renamedEtag = renamed.Headers.ETag!.ToString();

        // Description can be cleared explicitly.
        using HttpResponseMessage cleared = await PatchAsync(
            $"/api/v1/workspaces/{workspaceId}", renamedEtag, new { description = (string?)null });
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        using JsonDocument body = JsonDocument.Parse(await cleared.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("description").ValueKind);

        // Archived workspaces reject updates even for the owner.
        using HttpResponseMessage archived = await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/archive", token, new { });
        Assert.Equal(HttpStatusCode.OK, archived.StatusCode);
        using HttpResponseMessage fetched = await Client.GetAsync($"/api/v1/workspaces/{workspaceId}");
        Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);
        string archivedEtag = fetched.Headers.ETag!.ToString();
        Assert.Equal(HttpStatusCode.Conflict, (await PatchAsync(
            $"/api/v1/workspaces/{workspaceId}", archivedEtag, new { name = "after archive" })).StatusCode);

        _ = memberId;
        _ = guestId;
    }

    [Fact]
    public async Task Archive_delete_and_transfer_permission_branches()
    {
        await RegisterLoginAsync("wlc-del-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        (Guid workspaceId, _) = await CreateWorkspaceAsync(token, "WLC Delete", null);
        Guid ownerId = await UserIdAsync("wlc-del-owner@example.com");

        Guid memberId = await SeedMemberAsync(workspaceId, "wlc-del-member@example.com", "Member");
        Guid guestId = await SeedMemberAsync(workspaceId, "wlc-del-guest@example.com", "Guest");

        // A member cannot archive, delete or transfer.
        using HttpClient member = await LoginClientAsync("wlc-del-member@example.com");
        string memberToken = await IssueAntiforgeryTokenAsync(member);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostJsonAsync(
            $"/api/v1/workspaces/{workspaceId}/archive", memberToken, new { }, member)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await DeleteAsync(
            $"/api/v1/workspaces/{workspaceId}", "WLC Delete", member, memberToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostJsonAsync(
            $"/api/v1/workspaces/{workspaceId}/transfer-ownership", memberToken, new { targetUserId = memberId }, member)).StatusCode);

        // A guest cannot be a transfer target.
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync(
            $"/api/v1/workspaces/{workspaceId}/transfer-ownership", token, new { targetUserId = guestId })).StatusCode);

        // A non-member sees not found for the access check.
        using HttpClient outsider = await RegisterLoginClientAsync("wlc-del-outsider@example.com");
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/v1/workspaces/{workspaceId}/me")).StatusCode);
        outsider.Dispose();

        // Delete hides the workspace; subsequent deletes are not found because the
        // membership lookup excludes deleted workspaces.
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync(
            $"/api/v1/workspaces/{workspaceId}", "WLC Delete")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync(
            $"/api/v1/workspaces/{workspaceId}", "WLC Delete")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync(
            $"/api/v1/workspaces/{workspaceId}", "WLC Delete", member, memberToken)).StatusCode);

        _ = ownerId;
    }

    [Fact]
    public async Task Workspace_list_rejects_invalid_paging()
    {
        await RegisterLoginAsync("wlc-page@example.com");
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.GetAsync("/api/v1/workspaces?page=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.GetAsync("/api/v1/workspaces?pageSize=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.GetAsync("/api/v1/workspaces?pageSize=101")).StatusCode);
    }

    private async Task<(Guid Id, string ETag)> CreateWorkspaceAsync(string token, string name, string? description)
    {
        using HttpResponseMessage response = await PostJsonAsync(
            "/api/v1/workspaces", token, new { name, description });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Guid id = IdOf(response.Headers.Location!);
        return (id, response.Headers.ETag!.ToString());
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

    private async Task<HttpResponseMessage> PatchAsync(string path, string etag, object body, HttpClient? client = null, string? token = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, path);
        request.Headers.TryAddWithoutValidation("If-Match", etag);
        if (token is not null) request.Headers.Add("X-XSRF-TOKEN", token);
        else request.Headers.Add("X-XSRF-TOKEN", await IssueAntiforgeryTokenAsync(Client));
        request.Content = JsonContent.Create(body);
        return await (client ?? Client).SendAsync(request);
    }

    private async Task<HttpResponseMessage> DeleteAsync(string path, string confirmName, HttpClient? client = null, string? token = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, path);
        if (token is not null) request.Headers.Add("X-XSRF-TOKEN", token);
        else request.Headers.Add("X-XSRF-TOKEN", await IssueAntiforgeryTokenAsync(Client));
        request.Content = JsonContent.Create(new { confirmName });
        return await (client ?? Client).SendAsync(request);
    }

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);
}
