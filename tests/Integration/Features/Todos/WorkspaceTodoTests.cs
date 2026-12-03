using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Persistence;

using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Todos;

[Collection("Postgres")]
[Trait("Category", "TodoWorkspace")]
public sealed class WorkspaceTodoTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Create_in_workspace_requires_membership_and_rejects_archived_workspace()
    {
        Guid ownerId = await RegisterLoginAsync("ws-create-owner@example.com");
        Guid workspaceId = await SeedWorkspaceAsync(ownerId);
        string token = await IssueAntiforgeryTokenAsync();

        using HttpResponseMessage created = await CreateWorkspaceTodoAsync(token, workspaceId, "Workspace todo");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        await RegisterLoginAsync("ws-create-outsider@example.com");
        string outsiderToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage hidden = await CreateWorkspaceTodoAsync(outsiderToken, workspaceId, "Nope");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);

        await ArchiveWorkspaceAsync(workspaceId);
        await LoginAsync("ws-create-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage archived = await CreateWorkspaceTodoAsync(ownerToken, workspaceId, "Archived");
        Assert.Equal(HttpStatusCode.Conflict, archived.StatusCode);
        var problem = await archived.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("workspace_archived", problem!.Code);
    }

    [Fact]
    public async Task Personal_and_workspace_scopes_are_separated()
    {
        Guid ownerId = await RegisterLoginAsync("ws-scope-owner@example.com");
        Guid workspaceId = await SeedWorkspaceAsync(ownerId);
        string token = await IssueAntiforgeryTokenAsync();

        using HttpResponseMessage personal = await CreateTodoAsync(token, "Personal only");
        Assert.Equal(HttpStatusCode.Created, personal.StatusCode);
        using HttpResponseMessage workspace = await CreateWorkspaceTodoAsync(token, workspaceId, "Workspace only");
        Assert.Equal(HttpStatusCode.Created, workspace.StatusCode);

        using HttpResponseMessage personalList = await Client.GetAsync("/api/v1/todos?scope=personal");
        Assert.Equal(HttpStatusCode.OK, personalList.StatusCode);
        string personalJson = await personalList.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Personal only", personalJson);
        Assert.DoesNotContain("Workspace only", personalJson);

        using HttpResponseMessage workspaceList = await Client.GetAsync($"/api/v1/todos?scope=workspace&workspaceId={workspaceId}");
        Assert.Equal(HttpStatusCode.OK, workspaceList.StatusCode);
        string workspaceJson = await workspaceList.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Workspace only", workspaceJson);
        Assert.DoesNotContain("Personal only", workspaceJson);

        await RegisterLoginAsync("ws-scope-outsider@example.com");
        using HttpResponseMessage hidden = await Client.GetAsync($"/api/v1/todos?scope=workspace&workspaceId={workspaceId}");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
    }

    [Fact]
    public async Task Guest_sees_only_assigned_workspace_todos()
    {
        Guid ownerId = await RegisterLoginAsync("ws-guest-owner@example.com");
        Guid workspaceId = await SeedWorkspaceAsync(ownerId);
        string ownerToken = await IssueAntiforgeryTokenAsync();

        using HttpResponseMessage assignedResponse = await CreateWorkspaceTodoAsync(ownerToken, workspaceId, "Assigned to guest");
        using HttpResponseMessage otherResponse = await CreateWorkspaceTodoAsync(ownerToken, workspaceId, "Not assigned");
        Assert.Equal(HttpStatusCode.Created, assignedResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, otherResponse.StatusCode);
        Guid assignedId = IdOf(assignedResponse.Headers.Location!);

        Guid guestId = await RegisterLoginAsync("ws-guest@example.com");
        await SeedMembershipAsync(workspaceId, guestId, "Guest");
        await AssignAsync(assignedId, workspaceId, guestId, ownerId);

        using HttpResponseMessage list = await Client.GetAsync($"/api/v1/todos?scope=workspace&workspaceId={workspaceId}");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        string json = await list.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Assigned to guest", json);
        Assert.DoesNotContain("Not assigned", json);
    }

    [Fact]
    public async Task Workspace_is_immutable_and_archived_todo_is_read_only()
    {
        Guid ownerId = await RegisterLoginAsync("ws-immutable-owner@example.com");
        Guid workspaceId = await SeedWorkspaceAsync(ownerId);
        Guid otherWorkspaceId = await SeedWorkspaceAsync(ownerId, "Second");
        string token = await IssueAntiforgeryTokenAsync();

        using HttpResponseMessage created = await CreateWorkspaceTodoAsync(token, workspaceId, "Immutable");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Uri location = created.Headers.Location!;

        using HttpResponseMessage detail = await Client.GetAsync(location);
        string etag = detail.Headers.ETag!.ToString();

        using HttpRequestMessage move = new(HttpMethod.Patch, location);
        move.Headers.Add("X-XSRF-TOKEN", token);
        move.Headers.IfMatch.ParseAdd(etag);
        move.Content = JsonContent.Create(new { workspaceId = otherWorkspaceId });
        using HttpResponseMessage moved = await Client.SendAsync(move);
        Assert.Equal(HttpStatusCode.BadRequest, moved.StatusCode);
        var problem = await moved.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("workspace_immutable", problem!.Code);

        await ArchiveTodoAsync(IdOf(location));
        using HttpRequestMessage update = new(HttpMethod.Patch, location);
        update.Headers.Add("X-XSRF-TOKEN", token);
        update.Headers.IfMatch.ParseAdd(etag);
        update.Content = JsonContent.Create(new { title = "Changed" });
        using HttpResponseMessage archivedUpdate = await Client.SendAsync(update);
        Assert.Equal(HttpStatusCode.Conflict, archivedUpdate.StatusCode);

        using HttpRequestMessage archivedCompleteRequest = Post($"{location}/complete", token);
        using HttpResponseMessage archivedComplete = await Client.SendAsync(archivedCompleteRequest);
        Assert.Equal(HttpStatusCode.Conflict, archivedComplete.StatusCode);
    }

    [Fact]
    public async Task Duplicate_complete_writes_one_activity_row()
    {
        await RegisterLoginAsync("ws-activity@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateTodoAsync(token, "Activity");
        Uri location = created.Headers.Location!;
        Guid id = IdOf(location);

        using HttpRequestMessage complete1 = Post($"{location}/complete", token);
        using HttpResponseMessage first = await Client.SendAsync(complete1);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using HttpRequestMessage complete2 = Post($"{location}/complete", token);
        using HttpResponseMessage second = await Client.SendAsync(complete2);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        await using AppDbContext db = DbFixture.CreateContext();
        int count = await db.TodoActivities
            .CountAsync(activity => activity.TodoId == id && activity.ActivityType == Api.Domain.Collaboration.ActivityType.TodoCompleted,
                TestContext.Current.CancellationToken);
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Member_cannot_delete_another_members_todo_but_admin_can()
    {
        Guid ownerId = await RegisterLoginAsync("ws-delete-owner@example.com");
        Guid workspaceId = await SeedWorkspaceAsync(ownerId);
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreateWorkspaceTodoAsync(ownerToken, workspaceId, "Owner todo");
        Uri location = created.Headers.Location!;

        Guid memberId = await RegisterLoginAsync("ws-delete-member@example.com");
        await SeedMembershipAsync(workspaceId, memberId, "Member");
        string memberToken = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage memberDelete = new(HttpMethod.Delete, location);
        memberDelete.Headers.Add("X-XSRF-TOKEN", memberToken);
        using HttpResponseMessage denied = await Client.SendAsync(memberDelete);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        Guid adminId = await RegisterLoginAsync("ws-delete-admin@example.com");
        await SeedMembershipAsync(workspaceId, adminId, "Admin");
        string adminToken = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage adminDelete = new(HttpMethod.Delete, location);
        adminDelete.Headers.Add("X-XSRF-TOKEN", adminToken);
        using HttpResponseMessage deleted = await Client.SendAsync(adminDelete);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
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

    private async Task AssignAsync(Guid todoId, Guid workspaceId, Guid assigneeId, Guid assignedById)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO app.todo_assignees (id, todo_id, workspace_id, assignee_user_id, assigned_by_user_id, assigned_at)
            VALUES ({0}, {1}, {2}, {3}, {4}, now())
            """,
            new object[] { Guid.CreateVersion7(), todoId, workspaceId, assigneeId, assignedById },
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

    private async Task ArchiveTodoAsync(Guid todoId)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE app.todo_items SET archived_at = now() WHERE id = {0}",
            new object[] { todoId },
            TestContext.Current.CancellationToken);
    }

    private async Task<HttpResponseMessage> CreateTodoAsync(string token, string title)
    {
        using HttpRequestMessage request = Post("/api/v1/todos", token);
        request.Content = JsonContent.Create(new { title, priority = "Medium" });
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> CreateWorkspaceTodoAsync(string token, Guid workspaceId, string title)
    {
        using HttpRequestMessage request = Post("/api/v1/todos", token);
        request.Content = JsonContent.Create(new { title, priority = "Medium", workspaceId });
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
