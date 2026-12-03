using System.Net;
using System.Net.Http.Json;

using Api.Domain.Collaboration;
using Api.Domain.Notifications;
using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Collaboration;

[Collection("Postgres")]
[Trait("Category", "Collaboration")]
public sealed class CollaborationTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Assignment_is_validated_and_notifies_the_assignee()
    {
        Guid ownerId = await RegisterLoginAsync("col-assign-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await SeedWorkspaceAsync(ownerId);
        Guid memberId = Guid.CreateVersion7();
        await SeedUserAsync(memberId, "Assignee");
        await SeedMembershipAsync(workspaceId, memberId, "Member");
        Guid todoId = await CreateWorkspaceTodoAsync(token, workspaceId, "Assign me");

        using HttpRequestMessage assign = Post($"/api/v1/todos/{todoId}/assignees", token);
        assign.Content = JsonContent.Create(new { userId = memberId });
        using HttpResponseMessage assigned = await Client.SendAsync(assign);
        Assert.Equal(HttpStatusCode.Created, assigned.StatusCode);

        using HttpRequestMessage duplicate = Post($"/api/v1/todos/{todoId}/assignees", token);
        duplicate.Content = JsonContent.Create(new { userId = memberId });
        using HttpResponseMessage duplicateResponse = await Client.SendAsync(duplicate);
        Assert.Equal(HttpStatusCode.Conflict, duplicateResponse.StatusCode);

        await using AppDbContext db = DbFixture.CreateContext();
        Assert.Equal(1, await db.TodoAssignees.CountAsync(
            a => a.TodoId == todoId && a.AssigneeUserId == memberId && a.UnassignedAt == null,
            TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.Notifications.CountAsync(
            n => n.RecipientUserId == memberId && n.Category == NotificationCategory.TaskAssigned,
            TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.TodoActivities.CountAsync(
            a => a.TodoId == todoId && a.ActivityType == ActivityType.TodoAssigned,
            TestContext.Current.CancellationToken));

        using HttpRequestMessage remove = new(HttpMethod.Delete, $"/api/v1/todos/{todoId}/assignees/{memberId}");
        remove.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage removed = await Client.SendAsync(remove);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
    }

    [Fact]
    public async Task Personal_todo_cannot_be_assigned()
    {
        await RegisterLoginAsync("col-personal@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await CreatePersonalTodoAsync(token, "Personal");
        Guid todoId = IdOf(created.Headers.Location!);
        Guid other = Guid.CreateVersion7();
        await SeedUserAsync(other, "Other");

        using HttpRequestMessage assign = Post($"/api/v1/todos/{todoId}/assignees", token);
        assign.Content = JsonContent.Create(new { userId = other });
        using HttpResponseMessage response = await Client.SendAsync(assign);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("personal_todo_not_assignable", problem!.Code);
    }

    [Fact]
    public async Task Comments_mentions_revisions_and_deletion()
    {
        Guid ownerId = await RegisterLoginAsync("col-comment-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await SeedWorkspaceAsync(ownerId);
        Guid mentionedId = Guid.CreateVersion7();
        await SeedUserAsync(mentionedId, "Mentioned");
        await SeedMembershipAsync(workspaceId, mentionedId, "Member");
        Guid todoId = await CreateWorkspaceTodoAsync(token, workspaceId, "Comment me");

        using HttpRequestMessage add = Post($"/api/v1/todos/{todoId}/comments", token);
        add.Content = JsonContent.Create(new { body = "Please review", mentionedUserIds = new[] { mentionedId } });
        using HttpResponseMessage added = await Client.SendAsync(add);
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        Guid commentId = IdOf(added.Headers.Location!);

        using HttpResponseMessage list = await Client.GetAsync($"/api/v1/todos/{todoId}/comments");
        Assert.Contains("Please review", await list.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        await using (AppDbContext db = DbFixture.CreateContext())
        {
            Assert.Equal(1, await db.Notifications.CountAsync(
                n => n.RecipientUserId == mentionedId && n.Category == NotificationCategory.Mention,
                TestContext.Current.CancellationToken));
        }

        using HttpRequestMessage update = new(HttpMethod.Patch, $"/api/v1/todos/{todoId}/comments/{commentId}");
        update.Headers.Add("X-XSRF-TOKEN", token);
        update.Content = JsonContent.Create(new { body = "Updated text", mentionedUserIds = Array.Empty<Guid>() });
        using HttpResponseMessage updated = await Client.SendAsync(update);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        await using (AppDbContext db = DbFixture.CreateContext())
        {
            Assert.Equal(1, await db.TodoCommentRevisions.CountAsync(
                r => r.CommentId == commentId, TestContext.Current.CancellationToken));
        }

        using HttpRequestMessage delete = new(HttpMethod.Delete, $"/api/v1/todos/{todoId}/comments/{commentId}");
        delete.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage deleted = await Client.SendAsync(delete);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        using HttpResponseMessage afterDelete = await Client.GetAsync($"/api/v1/todos/{todoId}/comments");
        Assert.DoesNotContain("Updated text", await afterDelete.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Watch_unwatch_and_activity_are_available()
    {
        Guid ownerId = await RegisterLoginAsync("col-watch-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await SeedWorkspaceAsync(ownerId);
        Guid todoId = await CreateWorkspaceTodoAsync(token, workspaceId, "Watch me");

        using HttpRequestMessage watch = new(HttpMethod.Put, $"/api/v1/todos/{todoId}/watch");
        watch.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage watched = await Client.SendAsync(watch);
        Assert.Equal(HttpStatusCode.NoContent, watched.StatusCode);

        await using (AppDbContext db = DbFixture.CreateContext())
        {
            Assert.True(await db.TodoWatchers.AnyAsync(
                w => w.TodoId == todoId && w.UserId == ownerId, TestContext.Current.CancellationToken));
        }

        using HttpRequestMessage unwatch = new(HttpMethod.Delete, $"/api/v1/todos/{todoId}/watch");
        unwatch.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage unwatched = await Client.SendAsync(unwatch);
        Assert.Equal(HttpStatusCode.NoContent, unwatched.StatusCode);

        using HttpResponseMessage activity = await Client.GetAsync($"/api/v1/todos/{todoId}/activity");
        Assert.Equal(HttpStatusCode.OK, activity.StatusCode);
        Assert.Contains("TodoCreated", await activity.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Guest_sees_assigned_todo_and_can_comment()
    {
        Guid ownerId = await RegisterLoginAsync("col-guest-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await SeedWorkspaceAsync(ownerId);
        Guid todoId = await CreateWorkspaceTodoAsync(ownerToken, workspaceId, "Guest todo");

        using HttpClient guest = await RegisterLoginClientAsync("col-guest@example.com");
        Guid guestId = await UserIdAsync("col-guest@example.com");
        await SeedMembershipAsync(workspaceId, guestId, "Guest");
        string guestToken = await IssueAntiforgeryTokenAsync(guest);

        using HttpResponseMessage hidden = await guest.GetAsync($"/api/v1/todos/{todoId}");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);

        await AssignAsync(todoId, workspaceId, guestId, ownerId);

        using HttpResponseMessage visible = await guest.GetAsync($"/api/v1/todos/{todoId}");
        Assert.Equal(HttpStatusCode.OK, visible.StatusCode);

        using HttpRequestMessage comment = Post($"/api/v1/todos/{todoId}/comments", guestToken);
        comment.Content = JsonContent.Create(new { body = "Guest comment", mentionedUserIds = Array.Empty<Guid>() });
        using HttpResponseMessage commented = await guest.SendAsync(comment);
        Assert.Equal(HttpStatusCode.Created, commented.StatusCode);
        guest.Dispose();
    }

    private async Task<Guid> SeedWorkspaceAsync(Guid ownerId)
    {
        Guid workspaceId = Guid.CreateVersion7();
        await using AppDbContext db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO app.workspaces (id, name, owner_user_id, created_at, updated_at) VALUES ({0}, 'Team', {1}, now(), now())",
            new object[] { workspaceId, ownerId },
            TestContext.Current.CancellationToken);
        await SeedMembershipAsync(workspaceId, ownerId, "Owner");
        return workspaceId;
    }

    private async Task SeedUserAsync(Guid userId, string displayName)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO app.asp_net_users
                (id, display_name, email_confirmed, phone_number_confirmed, two_factor_enabled,
                 lockout_enabled, access_failed_count, created_at, updated_at)
            VALUES ({0}, {1}, false, false, false, false, 0, now(), now())
            """,
            new object[] { userId, displayName },
            TestContext.Current.CancellationToken);
    }

    private async Task SeedMembershipAsync(Guid workspaceId, Guid userId, string role)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO app.workspace_members (id, workspace_id, user_id, role, status, joined_at) VALUES ({0}, {1}, {2}, {3}, 'Active', now())",
            new object[] { Guid.CreateVersion7(), workspaceId, userId, role },
            TestContext.Current.CancellationToken);
    }

    private async Task AssignAsync(Guid todoId, Guid workspaceId, Guid assigneeId, Guid assignedById)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO app.todo_assignees (id, todo_id, workspace_id, assignee_user_id, assigned_by_user_id, assigned_at) VALUES ({0}, {1}, {2}, {3}, {4}, now())",
            new object[] { Guid.CreateVersion7(), todoId, workspaceId, assigneeId, assignedById },
            TestContext.Current.CancellationToken);
    }

    private async Task<Guid> CreateWorkspaceTodoAsync(string token, Guid workspaceId, string title)
    {
        using HttpRequestMessage request = Post("/api/v1/todos", token);
        request.Content = JsonContent.Create(new { title, priority = "Medium", workspaceId });
        using HttpResponseMessage response = await Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return IdOf(response.Headers.Location!);
    }

    private async Task<HttpResponseMessage> CreatePersonalTodoAsync(string token, string title)
    {
        using HttpRequestMessage request = Post("/api/v1/todos", token);
        request.Content = JsonContent.Create(new { title, priority = "Medium" });
        return await Client.SendAsync(request);
    }

    private async Task<HttpClient> RegisterLoginClientAsync(string email)
    {
        HttpClient client = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = true
        });
        using HttpResponseMessage registered = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = "Strong Password 123", displayName = "Guest" });
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        string confirm = Factory.EmailSender.ConfirmationTokenFor(email);
        await client.PostAsJsonAsync("/api/v1/auth/confirm-email", new { userId = registration!.UserId, token = confirm });
        await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "Strong Password 123", persistent = false });
        return client;
    }

    private async Task<Guid> UserIdAsync(string email)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        return await db.Users.AsNoTracking().Where(user => user.Email == email).Select(user => user.Id)
            .FirstAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<string> IssueAntiforgeryTokenAsync(HttpClient client)
    {
        using HttpResponseMessage response = await client.GetAsync("/api/v1/auth/antiforgery");
        var body = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
        return body!.Token;
    }

    private static HttpRequestMessage Post(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return request;
    }

    private static Guid IdOf(Uri location) =>
        Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record RegisterResponse(Guid UserId);
    private sealed record AntiforgeryResponse(string Token);
    private sealed record Problem(string Code);
}
