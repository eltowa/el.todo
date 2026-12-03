using System.Net;
using System.Net.Http.Json;

using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Workspaces;

[Collection("Postgres")]
[Trait("Category", "WorkspaceLifecycle")]
public sealed class WorkspaceLifecycleTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Create_list_get_and_access_round_trip()
    {
        await RegisterLoginAsync("ws-lifecycle@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        using HttpResponseMessage created = await CreateWorkspaceAsync(token, "Product Team", "desc");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Uri location = created.Headers.Location!;

        using HttpResponseMessage list = await Client.GetAsync("/api/v1/workspaces");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        string listJson = await list.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Product Team", listJson);

        using HttpResponseMessage detail = await Client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        Assert.NotNull(detail.Headers.ETag);

        using HttpResponseMessage access = await Client.GetAsync($"{location}/me");
        Assert.Equal(HttpStatusCode.OK, access.StatusCode);
        string accessJson = await access.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("\"role\":\"Owner\"", accessJson);
        Assert.Contains("WorkspaceUpdate", accessJson);

        await using AppDbContext db = DbFixture.CreateContext();
        Guid workspaceId = IdOf(location);
        Assert.Equal(1, await db.WorkspaceAuditEvents.CountAsync(
            e => e.WorkspaceId == workspaceId && e.EventType == "WorkspaceCreated", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Empty_name_is_rejected_and_duplicate_names_are_allowed()
    {
        await RegisterLoginAsync("ws-names@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        using HttpResponseMessage empty = await CreateWorkspaceAsync(token, "", null);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);

        using HttpResponseMessage first = await CreateWorkspaceAsync(token, "Duplicated", null);
        using HttpResponseMessage second = await CreateWorkspaceAsync(token, "Duplicated", null);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
    }

    [Fact]
    public async Task Owner_workspace_limit_is_twenty()
    {
        await RegisterLoginAsync("ws-limit@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        for (int i = 0; i < 20; i++)
        {
            using HttpResponseMessage created = await CreateWorkspaceAsync(token, $"Workspace {i}", null);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        using HttpResponseMessage over = await CreateWorkspaceAsync(token, "One too many", null);
        Assert.Equal(HttpStatusCode.Conflict, over.StatusCode);
        var problem = await over.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("workspace_limit_reached", problem!.Code);
    }

    [Fact]
    public async Task Update_requires_if_match_and_archive_is_idempotent()
    {
        await RegisterLoginAsync("ws-update@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateWorkspaceAsync(token, "Before", null);
        Uri location = created.Headers.Location!;
        using HttpResponseMessage detail = await Client.GetAsync(location);
        string etag = detail.Headers.ETag!.ToString();

        using HttpRequestMessage missing = new(HttpMethod.Patch, location);
        missing.Headers.Add("X-XSRF-TOKEN", token);
        missing.Content = JsonContent.Create(new { name = "After" });
        using HttpResponseMessage missingResponse = await Client.SendAsync(missing);
        Assert.Equal(HttpStatusCode.BadRequest, missingResponse.StatusCode);

        using HttpRequestMessage update = new(HttpMethod.Patch, location);
        update.Headers.Add("X-XSRF-TOKEN", token);
        update.Headers.IfMatch.ParseAdd(etag);
        update.Content = JsonContent.Create(new { name = "After" });
        using HttpResponseMessage updated = await Client.SendAsync(update);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        using HttpRequestMessage archive = Post($"{location}/archive", token);
        using HttpResponseMessage archived = await Client.SendAsync(archive);
        Assert.Equal(HttpStatusCode.OK, archived.StatusCode);
        using HttpResponseMessage archivedAgain = await Client.SendAsync(Post($"{location}/archive", token));
        Assert.Equal(HttpStatusCode.OK, archivedAgain.StatusCode);

        using HttpRequestMessage archivedUpdate = new(HttpMethod.Patch, location);
        archivedUpdate.Headers.Add("X-XSRF-TOKEN", token);
        archivedUpdate.Headers.IfMatch.ParseAdd(updated.Headers.ETag!.ToString());
        archivedUpdate.Content = JsonContent.Create(new { name = "Nope" });
        using HttpResponseMessage blocked = await Client.SendAsync(archivedUpdate);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        var problem = await blocked.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("workspace_archived", problem!.Code);
    }

    [Fact]
    public async Task Delete_requires_matching_name_and_hides_the_workspace()
    {
        await RegisterLoginAsync("ws-delete@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateWorkspaceAsync(token, "Delete Me", null);
        Uri location = created.Headers.Location!;

        using HttpRequestMessage mismatch = new(HttpMethod.Delete, location);
        mismatch.Headers.Add("X-XSRF-TOKEN", token);
        mismatch.Content = JsonContent.Create(new { confirmName = "Wrong" });
        using HttpResponseMessage mismatchResponse = await Client.SendAsync(mismatch);
        Assert.Equal(HttpStatusCode.BadRequest, mismatchResponse.StatusCode);

        using HttpRequestMessage delete = new(HttpMethod.Delete, location);
        delete.Headers.Add("X-XSRF-TOKEN", token);
        delete.Content = JsonContent.Create(new { confirmName = "Delete Me" });
        using HttpResponseMessage deleted = await Client.SendAsync(delete);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        using HttpResponseMessage hidden = await Client.GetAsync(location);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
    }

    [Fact]
    public async Task Transfer_ownership_moves_the_owner_role()
    {
        Guid ownerId = await RegisterLoginAsync("ws-transfer-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateWorkspaceAsync(ownerToken, "Transfer", null);
        Uri location = created.Headers.Location!;
        Guid workspaceId = IdOf(location);

        Guid memberId = Guid.CreateVersion7();
        await SeedUserAsync(memberId);
        await SeedMembershipAsync(workspaceId, memberId, "Member");

        using HttpRequestMessage same = Post($"{location}/transfer-ownership", ownerToken);
        same.Content = JsonContent.Create(new { targetUserId = ownerId });
        using HttpResponseMessage sameResponse = await Client.SendAsync(same);
        Assert.Equal(HttpStatusCode.Conflict, sameResponse.StatusCode);

        using HttpRequestMessage transfer = Post($"{location}/transfer-ownership", ownerToken);
        transfer.Content = JsonContent.Create(new { targetUserId = memberId });
        using HttpResponseMessage transferred = await Client.SendAsync(transfer);
        Assert.Equal(HttpStatusCode.OK, transferred.StatusCode);

        await using AppDbContext db = DbFixture.CreateContext();
        Workspace workspace = await db.Workspaces.SingleAsync(w => w.Id == workspaceId, TestContext.Current.CancellationToken);
        Assert.Equal(memberId, workspace.OwnerUserId);
        Assert.Equal(1, await db.WorkspaceMembers.CountAsync(
            m => m.WorkspaceId == workspaceId && m.Role == WorkspaceRole.Owner && m.Status == WorkspaceMemberStatus.Active,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Non_member_gets_not_found()
    {
        await RegisterLoginAsync("ws-hidden-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateWorkspaceAsync(token, "Hidden", null);
        Uri location = created.Headers.Location!;

        await RegisterLoginAsync("ws-hidden-outsider@example.com");
        using HttpResponseMessage detail = await Client.GetAsync(location);
        Assert.Equal(HttpStatusCode.NotFound, detail.StatusCode);
    }

    private async Task<HttpResponseMessage> CreateWorkspaceAsync(string token, string name, string? description)
    {
        using HttpRequestMessage request = Post("/api/v1/workspaces", token);
        request.Content = JsonContent.Create(new { name, description });
        return await Client.SendAsync(request);
    }

    private async Task SeedUserAsync(Guid userId)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO app.asp_net_users
                (id, display_name, email_confirmed, phone_number_confirmed, two_factor_enabled,
                 lockout_enabled, access_failed_count, created_at, updated_at)
            VALUES ({0}, 'Seeded User', false, false, false, false, 0, now(), now())
            """,
            new object[] { userId },
            TestContext.Current.CancellationToken);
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

    private static HttpRequestMessage Post(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return request;
    }

    private static Guid IdOf(Uri location) =>
        Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record Problem(string Code);
}
