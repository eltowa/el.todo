using System.Net;
using System.Net.Http.Json;

using Api.Domain.Collaboration;
using Api.Infrastructure.Persistence;

using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Todos;

[Collection("Postgres")]
[Trait("Category", "TodoRetrofit")]
public sealed class TodoRetrofitTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Removed_member_is_hidden_when_creating_a_workspace_todo()
    {
        Guid ownerId = await RegisterLoginAsync("retro-removed-owner@example.com");
        Guid workspaceId = await SeedWorkspaceAsync(ownerId);
        Guid removedId = await RegisterLoginAsync("retro-removed@example.com");
        await SeedMembershipAsync(workspaceId, removedId, "Member", status: "Removed");
        string token = await IssueAntiforgeryTokenAsync();

        using HttpResponseMessage created = await CreateWorkspaceTodoAsync(token, workspaceId, "Removed member");
        Assert.Equal(HttpStatusCode.NotFound, created.StatusCode);
    }

    [Fact]
    public async Task Mutation_in_an_archived_workspace_returns_workspace_archived()
    {
        Guid ownerId = await RegisterLoginAsync("retro-archived-owner@example.com");
        Guid workspaceId = await SeedWorkspaceAsync(ownerId);
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateWorkspaceTodoAsync(token, workspaceId, "Archived workspace todo");
        Uri location = created.Headers.Location!;
        using HttpResponseMessage detail = await Client.GetAsync(location);
        string etag = detail.Headers.ETag!.ToString();

        await ArchiveWorkspaceAsync(workspaceId);

        using HttpRequestMessage update = new(HttpMethod.Patch, location);
        update.Headers.Add("X-XSRF-TOKEN", token);
        update.Headers.IfMatch.ParseAdd(etag);
        update.Content = JsonContent.Create(new { title = "Nope" });
        using HttpResponseMessage response = await Client.SendAsync(update);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("workspace_archived", problem!.Code);
    }

    [Fact]
    public async Task Deleted_state_lists_only_owner_and_workspace_admin_todos()
    {
        Guid ownerId = await RegisterLoginAsync("retro-deleted-owner@example.com");
        Guid workspaceId = await SeedWorkspaceAsync(ownerId);
        string ownerToken = await IssueAntiforgeryTokenAsync();

        using HttpResponseMessage personal = await CreateTodoAsync(ownerToken, "Deleted personal");
        Guid personalId = IdOf(personal.Headers.Location!);
        using HttpResponseMessage workspace = await CreateWorkspaceTodoAsync(ownerToken, workspaceId, "Deleted workspace");
        Guid workspaceTodoId = IdOf(workspace.Headers.Location!);
        await DeleteAsync(personal.Headers.Location!, ownerToken);
        await DeleteAsync(workspace.Headers.Location!, ownerToken);

        using HttpResponseMessage ownerList = await Client.GetAsync("/api/v1/todos?state=deleted");
        Assert.Equal(HttpStatusCode.OK, ownerList.StatusCode);
        string ownerJson = await ownerList.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Deleted personal", ownerJson);
        Assert.Contains("Deleted workspace", ownerJson);

        Guid memberId = await RegisterLoginAsync("retro-deleted-member@example.com");
        await SeedMembershipAsync(workspaceId, memberId, "Member");
        using HttpResponseMessage memberList = await Client.GetAsync("/api/v1/todos?state=deleted");
        Assert.Equal(HttpStatusCode.OK, memberList.StatusCode);
        string memberJson = await memberList.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("Deleted workspace", memberJson);
        Assert.DoesNotContain("Deleted personal", memberJson);
    }

    [Fact]
    public async Task Restore_of_a_workspace_todo_requires_owner_or_admin()
    {
        Guid ownerId = await RegisterLoginAsync("retro-restore-owner@example.com");
        Guid workspaceId = await SeedWorkspaceAsync(ownerId);
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateWorkspaceTodoAsync(ownerToken, workspaceId, "Restore me");
        Uri location = created.Headers.Location!;
        await DeleteAsync(location, ownerToken);

        Guid memberId = await RegisterLoginAsync("retro-restore-member@example.com");
        await SeedMembershipAsync(workspaceId, memberId, "Member");
        string memberToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage memberRestore = await PostAsync($"{location}/restore", memberToken);
        Assert.Equal(HttpStatusCode.NotFound, memberRestore.StatusCode);

        Guid adminId = await RegisterLoginAsync("retro-restore-admin@example.com");
        await SeedMembershipAsync(workspaceId, adminId, "Admin");
        string adminToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage adminRestore = await PostAsync($"{location}/restore", adminToken);
        Assert.Equal(HttpStatusCode.OK, adminRestore.StatusCode);
    }

    [Fact]
    public async Task Scope_state_and_tag_mode_validation()
    {
        await RegisterLoginAsync("retro-validation@example.com");

        foreach (string path in new[]
        {
            "/api/v1/todos?scope=workspace",
            "/api/v1/todos?scope=bogus",
            "/api/v1/todos?state=bogus",
            "/api/v1/todos?tagMode=bogus"
        })
        {
            using HttpResponseMessage response = await Client.GetAsync(path);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    [Fact]
    public async Task Multi_value_status_priority_overdue_and_assigned_filters()
    {
        Guid ownerId = await RegisterLoginAsync("retro-filter-owner@example.com");
        Guid workspaceId = await SeedWorkspaceAsync(ownerId);
        string token = await IssueAntiforgeryTokenAsync();

        using HttpResponseMessage urgent = await CreateTodoAsync(token, "Urgent overdue", priority: "Urgent", dueAt: new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero));
        using HttpResponseMessage high = await CreateTodoAsync(token, "High task", priority: "High");
        using HttpResponseMessage low = await CreateTodoAsync(token, "Low task", priority: "Low");
        Assert.Equal(HttpStatusCode.Created, urgent.StatusCode);
        Assert.Equal(HttpStatusCode.Created, high.StatusCode);
        Assert.Equal(HttpStatusCode.Created, low.StatusCode);

        using HttpResponseMessage multi = await Client.GetAsync("/api/v1/todos?priority=Urgent&priority=High");
        string multiJson = await multi.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Urgent overdue", multiJson);
        Assert.Contains("High task", multiJson);
        Assert.DoesNotContain("Low task", multiJson);

        using HttpResponseMessage overdue = await Client.GetAsync("/api/v1/todos?overdue=true");
        string overdueJson = await overdue.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Urgent overdue", overdueJson);
        Assert.DoesNotContain("High task", overdueJson);

        Guid memberId = await RegisterLoginAsync("retro-filter-member@example.com");
        await SeedMembershipAsync(workspaceId, memberId, "Member");
        Guid assignedTodoId = Guid.CreateVersion7();
        await using (AppDbContext db = DbFixture.CreateContext())
        {
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO app.todo_items (id, owner_user_id, workspace_id, title, priority, status, created_at, updated_at) VALUES ({0}, {1}, {2}, 'Assigned to member', 'Medium', 'Pending', now(), now())",
                new object[] { assignedTodoId, ownerId, workspaceId },
                TestContext.Current.CancellationToken);
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO app.todo_assignees (id, todo_id, workspace_id, assignee_user_id, assigned_by_user_id, assigned_at) VALUES ({0}, {1}, {2}, {3}, {4}, now())",
                new object[] { Guid.CreateVersion7(), assignedTodoId, workspaceId, memberId, ownerId },
                TestContext.Current.CancellationToken);
        }

        using HttpResponseMessage assigned = await Client.GetAsync("/api/v1/todos?assignedToMe=true");
        string assignedJson = await assigned.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Assigned to member", assignedJson);
        Assert.DoesNotContain("Low task", assignedJson);
    }

    [Fact]
    public async Task Create_and_update_write_one_activity_row_each()
    {
        await RegisterLoginAsync("retro-activity@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateTodoAsync(token, "Activity todo");
        Uri location = created.Headers.Location!;
        Guid id = IdOf(location);

        using HttpResponseMessage detail = await Client.GetAsync(location);
        string etag = detail.Headers.ETag!.ToString();
        using HttpRequestMessage update = new(HttpMethod.Patch, location);
        update.Headers.Add("X-XSRF-TOKEN", token);
        update.Headers.IfMatch.ParseAdd(etag);
        update.Content = JsonContent.Create(new { title = "Activity todo changed" });
        using HttpResponseMessage updated = await Client.SendAsync(update);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        await using AppDbContext db = DbFixture.CreateContext();
        Assert.Equal(1, await db.TodoActivities.CountAsync(a => a.TodoId == id && a.ActivityType == ActivityType.TodoCreated, TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.TodoActivities.CountAsync(a => a.TodoId == id && a.ActivityType == ActivityType.TodoUpdated, TestContext.Current.CancellationToken));
    }

    private async Task<Guid> SeedWorkspaceAsync(Guid ownerId, string name = "Team")
    {
        Guid workspaceId = Guid.CreateVersion7();
        await using AppDbContext db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO app.workspaces (id, name, owner_user_id, created_at, updated_at) VALUES ({0}, {1}, {2}, now(), now())",
            new object[] { workspaceId, name, ownerId },
            TestContext.Current.CancellationToken);
        await SeedMembershipAsync(workspaceId, ownerId, "Owner");
        return workspaceId;
    }

    private async Task SeedMembershipAsync(Guid workspaceId, Guid userId, string role, string status = "Active")
    {
        await using AppDbContext db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO app.workspace_members (id, workspace_id, user_id, role, status, joined_at, ended_at)
            VALUES ({0}, {1}, {2}, {3}, {4}, now(), CASE WHEN {4} = 'Active' THEN NULL ELSE now() END)
            """,
            new object[] { Guid.CreateVersion7(), workspaceId, userId, role, status },
            TestContext.Current.CancellationToken);
    }

    private async Task ArchiveWorkspaceAsync(Guid workspaceId)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE app.workspaces SET status = 'Archived', archived_at = now() WHERE id = {0}",
            new object[] { workspaceId },
            TestContext.Current.CancellationToken);
    }

    private async Task<HttpResponseMessage> CreateTodoAsync(
        string token,
        string title,
        string priority = "Medium",
        DateTimeOffset? dueAt = null)
    {
        using HttpRequestMessage request = Post("/api/v1/todos", token);
        request.Content = JsonContent.Create(new { title, priority, dueAt });
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> CreateWorkspaceTodoAsync(string token, Guid workspaceId, string title)
    {
        using HttpRequestMessage request = Post("/api/v1/todos", token);
        request.Content = JsonContent.Create(new { title, priority = "Medium", workspaceId });
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> DeleteAsync(Uri location, string token)
    {
        using HttpRequestMessage request = new(HttpMethod.Delete, location);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PostAsync(string path, string token)
    {
        using HttpRequestMessage request = Post(path, token);
        return await Client.SendAsync(request);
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
