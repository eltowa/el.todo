using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Infrastructure.Security;
using Api.Services.Workspaces;

using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Security;

[Collection("Postgres")]
[Trait("Category", "Security")]
public sealed class TodoAccessVisibilityTests(PostgresApiFixture fixture)
{
    [Fact]
    public async Task VisibleTo_applies_personal_workspace_member_and_guest_rules()
    {
        var ct = TestContext.Current.CancellationToken;
        await fixture.ResetAsync(ct);
        await using AppDbContext db = fixture.CreateContext();
        Seeded seeded = await SeedAsync(db, ct);
        var access = new TodoAccess(db, new WorkspaceAccess(db));

        List<Guid> ownerVisible = await access.VisibleTo(db.TodoItems.AsNoTracking(), seeded.OwnerId)
            .Select(todo => todo.Id)
            .ToListAsync(ct);
        Assert.Contains(seeded.PersonalOwnerTodoId, ownerVisible);
        Assert.DoesNotContain(seeded.PersonalOtherTodoId, ownerVisible);
        Assert.Contains(seeded.WorkspaceTodoId, ownerVisible);
        Assert.Contains(seeded.GuestAssignedTodoId, ownerVisible);

        List<Guid> memberVisible = await access.VisibleTo(db.TodoItems.AsNoTracking(), seeded.MemberId)
            .Select(todo => todo.Id)
            .ToListAsync(ct);
        Assert.DoesNotContain(seeded.PersonalOwnerTodoId, memberVisible);
        Assert.DoesNotContain(seeded.PersonalOtherTodoId, memberVisible);
        Assert.Contains(seeded.WorkspaceTodoId, memberVisible);
        Assert.Contains(seeded.GuestAssignedTodoId, memberVisible);

        List<Guid> guestVisible = await access.VisibleTo(db.TodoItems.AsNoTracking(), seeded.GuestId)
            .Select(todo => todo.Id)
            .ToListAsync(ct);
        Assert.DoesNotContain(seeded.WorkspaceTodoId, guestVisible);
        Assert.Contains(seeded.GuestAssignedTodoId, guestVisible);

        List<Guid> outsiderVisible = await access.VisibleTo(db.TodoItems.AsNoTracking(), seeded.OutsiderId)
            .Select(todo => todo.Id)
            .ToListAsync(ct);
        Assert.Equal(new[] { seeded.PersonalOtherTodoId }, outsiderVisible);
    }

    [Fact]
    public async Task VisibleTo_keeps_reads_in_an_archived_workspace()
    {
        var ct = TestContext.Current.CancellationToken;
        await fixture.ResetAsync(ct);
        await using AppDbContext db = fixture.CreateContext();
        Seeded seeded = await SeedAsync(db, ct);
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE app.workspaces SET status = 'Archived', archived_at = now() WHERE id = {0}",
            new object[] { seeded.WorkspaceId },
            ct);
        var access = new TodoAccess(db, new WorkspaceAccess(db));

        List<Guid> memberVisible = await access.VisibleTo(db.TodoItems.AsNoTracking(), seeded.MemberId)
            .Select(todo => todo.Id)
            .ToListAsync(ct);
        Assert.Contains(seeded.WorkspaceTodoId, memberVisible);
        Assert.Contains(seeded.GuestAssignedTodoId, memberVisible);

        List<Guid> guestVisible = await access.VisibleTo(db.TodoItems.AsNoTracking(), seeded.GuestId)
            .Select(todo => todo.Id)
            .ToListAsync(ct);
        Assert.Contains(seeded.GuestAssignedTodoId, guestVisible);
    }

    [Fact]
    public async Task VisibleTo_hides_everything_in_a_deleted_workspace()
    {
        var ct = TestContext.Current.CancellationToken;
        await fixture.ResetAsync(ct);
        await using AppDbContext db = fixture.CreateContext();
        Seeded seeded = await SeedAsync(db, ct);
        await db.Database.ExecuteSqlRawAsync(
            """
            UPDATE app.workspaces
            SET status = 'Deleted', archived_at = NULL, deleted_at = now()
            WHERE id = {0}
            """,
            new object[] { seeded.WorkspaceId },
            ct);
        var access = new TodoAccess(db, new WorkspaceAccess(db));

        Assert.Equal(
            new[] { seeded.PersonalOwnerTodoId },
            await access.VisibleTo(db.TodoItems.AsNoTracking(), seeded.OwnerId)
                .Select(todo => todo.Id)
                .ToListAsync(ct));
        Assert.Empty(await access.VisibleTo(db.TodoItems.AsNoTracking(), seeded.MemberId)
            .Select(todo => todo.Id)
            .ToListAsync(ct));
        Assert.Empty(await access.VisibleTo(db.TodoItems.AsNoTracking(), seeded.GuestId)
            .Select(todo => todo.Id)
            .ToListAsync(ct));
    }

    [Fact]
    public async Task WorkspaceAccess_returns_live_membership_and_honours_archived_mutations()
    {
        var ct = TestContext.Current.CancellationToken;
        await fixture.ResetAsync(ct);
        await using AppDbContext db = fixture.CreateContext();
        Seeded seeded = await SeedAsync(db, ct);
        var access = new WorkspaceAccess(db);

        Membership? membership = await access.GetMembershipAsync(seeded.WorkspaceId, seeded.MemberId, ct);
        Assert.NotNull(membership);
        Assert.True(membership!.IsActive);
        Assert.Equal(WorkspaceRole.Member, membership.Role);
        Assert.Equal(WorkspaceStatus.Active, membership.WorkspaceStatus);
        Assert.True(access.Has(membership, Api.Domain.Workspaces.WorkspacePermission.TodoCreate));
        Assert.False(access.Has(membership, Api.Domain.Workspaces.WorkspacePermission.WorkspaceUpdate));

        Assert.Null(await access.GetMembershipAsync(seeded.WorkspaceId, seeded.OutsiderId, ct));

        await db.Database.ExecuteSqlRawAsync(
            "UPDATE app.workspaces SET status = 'Archived', archived_at = now() WHERE id = {0}",
            new object[] { seeded.WorkspaceId },
            ct);
        Membership? archived = await access.GetMembershipAsync(seeded.WorkspaceId, seeded.MemberId, ct);
        Assert.NotNull(archived);
        Assert.Equal(WorkspaceStatus.Archived, archived!.WorkspaceStatus);
        Assert.True(access.Has(archived, Api.Domain.Workspaces.WorkspacePermission.TodoView));
        Assert.False(access.Has(archived, Api.Domain.Workspaces.WorkspacePermission.TodoCreate));
        Assert.False(access.Has(archived, Api.Domain.Workspaces.WorkspacePermission.WorkspaceArchive));

        await db.Database.ExecuteSqlRawAsync(
            """
            UPDATE app.workspaces
            SET status = 'Deleted', archived_at = NULL, deleted_at = now()
            WHERE id = {0}
            """,
            new object[] { seeded.WorkspaceId },
            ct);
        Assert.Null(await access.GetMembershipAsync(seeded.WorkspaceId, seeded.MemberId, ct));
    }

    private static async Task<Seeded> SeedAsync(AppDbContext db, CancellationToken ct)
    {
        Guid ownerId = Guid.CreateVersion7();
        Guid memberId = Guid.CreateVersion7();
        Guid guestId = Guid.CreateVersion7();
        Guid outsiderId = Guid.CreateVersion7();
        Guid workspaceId = Guid.CreateVersion7();
        Guid personalOwnerTodoId = Guid.CreateVersion7();
        Guid personalOtherTodoId = Guid.CreateVersion7();
        Guid workspaceTodoId = Guid.CreateVersion7();
        Guid guestAssignedTodoId = Guid.CreateVersion7();

        foreach (Guid userId in new[] { ownerId, memberId, guestId, outsiderId })
        {
            await db.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO app.asp_net_users
                    (id, display_name, email_confirmed, phone_number_confirmed, two_factor_enabled,
                     lockout_enabled, access_failed_count, created_at, updated_at)
                VALUES ({0}, 'User', false, false, false, false, 0, now(), now())
                """,
                new object[] { userId },
                ct);
        }

        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO app.workspaces (id, name, owner_user_id, created_at, updated_at) VALUES ({0}, 'Team', {1}, now(), now())",
            new object[] { workspaceId, ownerId },
            ct);

        await InsertMemberAsync(db, workspaceId, ownerId, "Owner", ct);
        await InsertMemberAsync(db, workspaceId, memberId, "Member", ct);
        await InsertMemberAsync(db, workspaceId, guestId, "Guest", ct);

        await InsertTodoAsync(db, personalOwnerTodoId, ownerId, null, ct);
        await InsertTodoAsync(db, personalOtherTodoId, outsiderId, null, ct);
        await InsertTodoAsync(db, workspaceTodoId, ownerId, workspaceId, ct);
        await InsertTodoAsync(db, guestAssignedTodoId, ownerId, workspaceId, ct);

        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO app.todo_assignees
                (id, todo_id, workspace_id, assignee_user_id, assigned_by_user_id, assigned_at)
            VALUES ({0}, {1}, {2}, {3}, {4}, now())
            """,
            new object[] { Guid.CreateVersion7(), guestAssignedTodoId, workspaceId, guestId, ownerId },
            ct);

        return new Seeded(
            ownerId,
            memberId,
            guestId,
            outsiderId,
            workspaceId,
            personalOwnerTodoId,
            personalOtherTodoId,
            workspaceTodoId,
            guestAssignedTodoId);
    }

    private static Task<int> InsertMemberAsync(
        AppDbContext db,
        Guid workspaceId,
        Guid userId,
        string role,
        CancellationToken ct) =>
        db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO app.workspace_members (id, workspace_id, user_id, role, status, joined_at)
            VALUES ({0}, {1}, {2}, {3}, 'Active', now())
            """,
            new object[] { Guid.CreateVersion7(), workspaceId, userId, role },
            ct);

    private static Task<int> InsertTodoAsync(
        AppDbContext db,
        Guid todoId,
        Guid ownerId,
        Guid? workspaceId,
        CancellationToken ct) =>
        workspaceId.HasValue
            ? db.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO app.todo_items
                    (id, owner_user_id, workspace_id, title, priority, status, created_at, updated_at)
                VALUES ({0}, {1}, {2}, 'Todo', 'Medium', 'Pending', now(), now())
                """,
                new object[] { todoId, ownerId, workspaceId.Value },
                ct)
            : db.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO app.todo_items
                    (id, owner_user_id, title, priority, status, created_at, updated_at)
                VALUES ({0}, {1}, 'Todo', 'Medium', 'Pending', now(), now())
                """,
                new object[] { todoId, ownerId },
                ct);

    private sealed record Seeded(
        Guid OwnerId,
        Guid MemberId,
        Guid GuestId,
        Guid OutsiderId,
        Guid WorkspaceId,
        Guid PersonalOwnerTodoId,
        Guid PersonalOtherTodoId,
        Guid WorkspaceTodoId,
        Guid GuestAssignedTodoId);
}
