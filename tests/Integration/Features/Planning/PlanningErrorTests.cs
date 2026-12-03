using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Planning;

/// <summary>
/// Exercises the authorization, validation and not-found branches of the planning
/// and access-control endpoints that happy-path tests never reach.
/// </summary>
[Collection("Postgres")]
[Trait("Category", "Planning")]
public sealed class PlanningErrorTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Unauthenticated_requests_are_rejected()
    {
        using HttpClient anon = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false,
        });

        using HttpResponseMessage projects = await anon.GetAsync("/api/v1/workspaces/11111111-1111-1111-1111-111111111111/projects");
        Assert.Equal(HttpStatusCode.Unauthorized, projects.StatusCode);

        using HttpResponseMessage views = await anon.GetAsync("/api/v1/saved-views");
        Assert.Equal(HttpStatusCode.Unauthorized, views.StatusCode);

        using HttpResponseMessage favorites = await anon.GetAsync("/api/v1/favorites");
        Assert.Equal(HttpStatusCode.Unauthorized, favorites.StatusCode);
    }

    [Fact]
    public async Task Guest_is_denied_every_planning_mutation()
    {
        await RegisterLoginAsync("plan-err-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", ownerToken, new { name = "Errors", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);

        using HttpClient guest = await RegisterLoginClientAsync("plan-err-guest@example.com");
        Guid guestId = await UserIdAsync("plan-err-guest@example.com");
        await SeedMembershipAsync(workspaceId, guestId, "Guest");
        string guestToken = await IssueAntiforgeryTokenAsync(guest);

        Assert.Equal(HttpStatusCode.Forbidden, (await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/projects", guestToken, new { name = "X" }, guest)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/cycles", guestToken, new { name = "C", startsOn = "2026-12-01", endsOn = "2026-12-02" }, guest)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/roles", guestToken, new { name = "R", permissions = Array.Empty<string>() }, guest)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutJsonAsync($"/api/v1/workspaces/{workspaceId}/members/{guestId}/role", guestToken, new { role = "Member", customRoleId = (Guid?)null }, guest)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutJsonAsync($"/api/v1/workspaces/{workspaceId}/members/{guestId}/grants", guestToken, new { grants = Array.Empty<object>() }, guest)).StatusCode);

        using HttpResponseMessage perms = await guest.GetAsync($"/api/v1/workspaces/{workspaceId}/members/{guestId}/permissions");
        Assert.Equal(HttpStatusCode.Forbidden, perms.StatusCode);

        guest.Dispose();
    }

    [Fact]
    public async Task Unknown_ids_return_not_found()
    {
        await RegisterLoginAsync("plan-404@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", token, new { name = "NotFound", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);
        Guid missing = Guid.CreateVersion7();

        using HttpResponseMessage project = await Client.GetAsync($"/api/v1/workspaces/{workspaceId}/projects/{missing}");
        Assert.Equal(HttpStatusCode.NotFound, project.StatusCode);

        using HttpResponseMessage roles = await Client.GetAsync($"/api/v1/workspaces/{missing}/roles");
        Assert.Equal(HttpStatusCode.NotFound, roles.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await PatchJsonAsync($"/api/v1/workspaces/{workspaceId}/projects/{missing}", token, new { name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync($"/api/v1/workspaces/{workspaceId}/projects/{missing}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/projects/{missing}/milestones", token, new { name = "m" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PatchJsonAsync($"/api/v1/workspaces/{workspaceId}/cycles/{missing}", token, new { name = "c", startsOn = "2026-12-01", endsOn = "2026-12-02" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync($"/api/v1/workspaces/{workspaceId}/cycles/{missing}", token)).StatusCode);
    }

    [Fact]
    public async Task Project_and_cycle_validation_errors()
    {
        await RegisterLoginAsync("plan-validate@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Validate", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/projects", token, new { name = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/projects", token, new { name = "P", status = "Nonsense" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/cycles", token, new { name = "C", startsOn = "2026-12-10", endsOn = "2026-12-01" })).StatusCode);

        // Create a valid project and cycle, then hit the update validation branch.
        using HttpResponseMessage projectResponse = await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/projects", token, new { name = "Valid" });
        Guid projectId = IdOf(projectResponse.Headers.Location!);
        using HttpResponseMessage cycleResponse = await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/cycles", token, new { name = "Cycle", startsOn = "2026-12-01", endsOn = "2026-12-14" });
        Guid cycleId = IdOf(cycleResponse.Headers.Location!);

        Assert.Equal(HttpStatusCode.BadRequest, (await PatchJsonAsync($"/api/v1/workspaces/{workspaceId}/projects/{projectId}", token, new { name = "Valid", status = "Nope" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PatchJsonAsync($"/api/v1/workspaces/{workspaceId}/cycles/{cycleId}", token, new { name = "Cycle", startsOn = "2026-12-14", endsOn = "2026-12-01" })).StatusCode);

        // Duplicate project name is allowed; delete is idempotent-ish (second delete 404).
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/workspaces/{workspaceId}/projects/{projectId}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync($"/api/v1/workspaces/{workspaceId}/projects/{projectId}", token)).StatusCode);
    }

    [Fact]
    public async Task Todo_relation_and_planning_error_paths()
    {
        await RegisterLoginAsync("plan-todo-err@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", token, new { name = "TodoErrors", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);

        Guid first = await CreateTodoAsync(token, workspaceId, "First");
        Guid second = await CreateTodoAsync(token, workspaceId, "Second");

        // Unknown relation type.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/todos/{first}/relations", token, new { targetTodoId = second, type = "Nope" })).StatusCode);
        // Cross-workspace / self relation.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/todos/{first}/relations", token, new { targetTodoId = first, type = "Blocks" })).StatusCode);

        using HttpResponseMessage relationResponse = await PostJsonAsync($"/api/v1/todos/{first}/relations", token, new { targetTodoId = second, type = "Blocks" });
        Assert.Equal(HttpStatusCode.Created, relationResponse.StatusCode);
        // Duplicate relation.
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync($"/api/v1/todos/{first}/relations", token, new { targetTodoId = second, type = "Blocks" })).StatusCode);

        Guid relationId = IdOf(relationResponse.Headers.Location!);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/todos/{first}/relations/{relationId}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync($"/api/v1/todos/{first}/relations/{relationId}", token)).StatusCode);

        // Planning validation: bad estimate and unknown project.
        Assert.Equal(HttpStatusCode.BadRequest, (await PatchJsonAsync($"/api/v1/todos/{first}/planning", token, new { estimate = 999 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PatchJsonAsync($"/api/v1/todos/{first}/planning", token, new { projectId = Guid.CreateVersion7() })).StatusCode);

        // Unknown todo.
        Assert.Equal(HttpStatusCode.NotFound, (await PatchJsonAsync($"/api/v1/todos/{Guid.CreateVersion7()}/planning", token, new { estimate = 1 })).StatusCode);
    }

    [Fact]
    public async Task Saved_view_and_favorite_error_paths()
    {
        await RegisterLoginAsync("plan-view-err@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync("/api/v1/saved-views", token, new { name = "" })).StatusCode);

        using HttpResponseMessage viewResponse = await PostJsonAsync("/api/v1/saved-views", token, new { name = "Mine", filter = new { status = "Pending" } });
        Guid viewId = IdOf(viewResponse.Headers.Location!);
        Assert.Equal(HttpStatusCode.BadRequest, (await PatchJsonAsync($"/api/v1/saved-views/{viewId}", token, new { name = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PatchJsonAsync($"/api/v1/saved-views/{Guid.CreateVersion7()}", token, new { name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync($"/api/v1/saved-views/{Guid.CreateVersion7()}", token)).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await PutAsync("/api/v1/favorites/Nonsense/11111111-1111-1111-1111-111111111111", token)).StatusCode);
        // Removing a favorite that does not exist is idempotent.
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/v1/favorites/Project/{Guid.CreateVersion7()}", token)).StatusCode);
    }

    [Fact]
    public async Task Role_error_paths()
    {
        await RegisterLoginAsync("plan-role-err@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", token, new { name = "RoleErrors", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/roles", token, new { name = "Bad", permissions = new[] { "NotAPermission" } })).StatusCode);

        using HttpResponseMessage roleResponse = await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/roles", token, new { name = "Reviewer", permissions = new[] { "ReportsView" } });
        Guid roleId = IdOf(roleResponse.Headers.Location!);

        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/roles", token, new { name = "Reviewer", permissions = Array.Empty<string>() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PatchJsonAsync($"/api/v1/workspaces/{workspaceId}/roles/{roleId}", token, new { name = "Reviewer", permissions = new[] { "Nope" } })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PatchJsonAsync($"/api/v1/workspaces/{workspaceId}/roles/{Guid.CreateVersion7()}", token, new { name = "x", permissions = Array.Empty<string>() })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync($"/api/v1/workspaces/{workspaceId}/roles/{Guid.CreateVersion7()}", token)).StatusCode);
    }

    private async Task<Guid> CreateTodoAsync(string token, Guid workspaceId, string title)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/todos", token, new { title, description = (string?)null, priority = "Medium", workspaceId });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return IdOf(response.Headers.Location!);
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

    private async Task<HttpResponseMessage> PutJsonAsync(string path, string token, object body, HttpClient? client = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await (client ?? Client).SendAsync(request);
    }

    private async Task<HttpResponseMessage> PutAsync(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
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
