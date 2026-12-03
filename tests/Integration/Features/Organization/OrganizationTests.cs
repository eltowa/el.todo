using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Organization;

[Collection("Postgres")]
[Trait("Category", "Organization")]
public sealed class OrganizationTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Personal_category_create_duplicate_and_update()
    {
        await RegisterLoginAsync("org-personal@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        using HttpResponseMessage created = await PostJsonAsync("/api/v1/categories", token, new { name = "Work", workspaceId = (Guid?)null, color = "#3366FF" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Guid categoryId = IdOf(created.Headers.Location!);

        using HttpResponseMessage duplicate = await PostJsonAsync("/api/v1/categories", token, new { name = "work", workspaceId = (Guid?)null, color = (string?)null });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var problem = await duplicate.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("duplicate_name", problem!.Code);

        using HttpResponseMessage list = await Client.GetAsync("/api/v1/categories");
        Assert.Contains("Work", await list.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        uint version;
        await using (AppDbContext db = DbFixture.CreateContext())
        {
            version = (await db.Categories.AsNoTracking().SingleAsync(c => c.Id == categoryId, TestContext.Current.CancellationToken)).Version;
        }

        using HttpRequestMessage update = new(HttpMethod.Patch, $"/api/v1/categories/{categoryId}");
        update.Headers.Add("X-XSRF-TOKEN", token);
        update.Headers.IfMatch.ParseAdd($"W/\"{version}\"");
        update.Content = JsonContent.Create(new { name = "Deep Work", color = (string?)null });
        using HttpResponseMessage updated = await Client.SendAsync(update);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
    }

    [Fact]
    public async Task Workspace_category_requires_organization_manage()
    {
        Guid ownerId = await RegisterLoginAsync("org-ws-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await SeedWorkspaceAsync(ownerId);

        using HttpResponseMessage created = await PostJsonAsync("/api/v1/categories", ownerToken, new { name = "Team Cat", workspaceId, color = (string?)null });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        Guid memberId = Guid.CreateVersion7();
        await SeedUserAsync(memberId, "Member");
        await SeedMembershipAsync(workspaceId, memberId, "Member");

        await using AppDbContext db = DbFixture.CreateContext();
        Assert.Equal(1, await db.Categories.CountAsync(c => c.WorkspaceId == workspaceId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Delete_category_clears_todo_category()
    {
        await RegisterLoginAsync("org-delete@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/categories", token, new { name = "Temp", workspaceId = (Guid?)null, color = (string?)null });
        Guid categoryId = IdOf(created.Headers.Location!);

        using HttpResponseMessage todo = await PostJsonAsync("/api/v1/todos", token, new { title = "Categorized", priority = "Medium", categoryId });
        Assert.Equal(HttpStatusCode.Created, todo.StatusCode);
        Guid todoId = IdOf(todo.Headers.Location!);

        using HttpRequestMessage delete = new(HttpMethod.Delete, $"/api/v1/categories/{categoryId}");
        delete.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage deleted = await Client.SendAsync(delete);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        await using AppDbContext db = DbFixture.CreateContext();
        Assert.Null((await db.TodoItems.AsNoTracking().SingleAsync(t => t.Id == todoId, TestContext.Current.CancellationToken)).CategoryId);
    }

    [Fact]
    public async Task Tag_assignment_scope_and_filtering()
    {
        await RegisterLoginAsync("org-tag@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        using HttpResponseMessage tag = await PostJsonAsync("/api/v1/tags", token, new { name = "Urgent tag", workspaceId = (Guid?)null, color = (string?)null });
        Assert.Equal(HttpStatusCode.Created, tag.StatusCode);
        Guid tagId = IdOf(tag.Headers.Location!);

        using HttpResponseMessage todo = await PostJsonAsync("/api/v1/todos", token, new { title = "Tagged todo", priority = "Medium" });
        Guid todoId = IdOf(todo.Headers.Location!);

        using HttpRequestMessage assign = new(HttpMethod.Put, $"/api/v1/todos/{todoId}/tags/{tagId}");
        assign.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage assigned = await Client.SendAsync(assign);
        Assert.Equal(HttpStatusCode.NoContent, assigned.StatusCode);

        using HttpRequestMessage assignAgain = new(HttpMethod.Put, $"/api/v1/todos/{todoId}/tags/{tagId}");
        assignAgain.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage assignedAgain = await Client.SendAsync(assignAgain);
        Assert.Equal(HttpStatusCode.NoContent, assignedAgain.StatusCode);

        using HttpResponseMessage filtered = await Client.GetAsync($"/api/v1/todos?tagId={tagId}&tagMode=all");
        Assert.Contains("Tagged todo", await filtered.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        using HttpRequestMessage remove = new(HttpMethod.Delete, $"/api/v1/todos/{todoId}/tags/{tagId}");
        remove.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage removed = await Client.SendAsync(remove);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
    }

    [Fact]
    public async Task Tag_scope_mismatch_is_rejected()
    {
        Guid ownerId = await RegisterLoginAsync("org-mismatch@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await SeedWorkspaceAsync(ownerId);

        using HttpResponseMessage personalTag = await PostJsonAsync("/api/v1/tags", token, new { name = "Personal tag", workspaceId = (Guid?)null, color = (string?)null });
        Guid personalTagId = IdOf(personalTag.Headers.Location!);

        using HttpResponseMessage workspaceTodo = await PostJsonAsync("/api/v1/todos", token, new { title = "Workspace todo", priority = "Medium", workspaceId });
        Guid todoId = IdOf(workspaceTodo.Headers.Location!);

        using HttpRequestMessage assign = new(HttpMethod.Put, $"/api/v1/todos/{todoId}/tags/{personalTagId}");
        assign.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage assigned = await Client.SendAsync(assign);
        Assert.Equal(HttpStatusCode.Conflict, assigned.StatusCode);
        var problem = await assigned.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("tag_scope_mismatch", problem!.Code);
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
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
            "INSERT INTO app.asp_net_users (id, display_name, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count, created_at, updated_at) VALUES ({0}, {1}, false, false, false, false, 0, now(), now())",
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

    private static Guid IdOf(Uri location) =>
        Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record Problem(string Code);
}
