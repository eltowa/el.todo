using Api.Common.Http;
using Api.Common.Paging;

using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Workspaces;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Workspaces.WorkspaceMembers;

public static class GetWorkspaceMembers
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/workspaces/{id:guid}/members", async (
                Guid id,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                HttpContext http,
                int page = 1,
                int pageSize = 25) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                Membership? membership = await access.GetMembershipAsync(id, userId, http.RequestAborted);
                if (membership is null) return Results.NotFound();
                if (!access.Has(membership, WorkspacePermission.MembersView))
                    return Results.Json(Error.Forbidden("permission_denied", "Guests cannot view members.").ToProblemDetails(http), statusCode: 403);

                bool canSeeEmail = membership.Role is WorkspaceRole.Owner or WorkspaceRole.Admin;
                IQueryable<WorkspaceMemberResponse> projected =
                    from member in db.WorkspaceMembers.AsNoTracking()
                    join user in db.Users.AsNoTracking() on member.UserId equals user.Id
                    where member.WorkspaceId == id && member.Status == WorkspaceMemberStatus.Active
                    orderby member.JoinedAt, member.Id
                    select new WorkspaceMemberResponse(
                        member.UserId,
                        user.DisplayName,
                        user.AvatarUrl,
                        member.Role.ToString(),
                        member.Status.ToString(),
                        member.JoinedAt,
                        canSeeEmail ? user.Email : null);

                int total = await projected.CountAsync(http.RequestAborted);
                List<WorkspaceMemberResponse> items = await projected
                    .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(http.RequestAborted);
                int totalPages = (int)Math.Ceiling(total / (double)pageSize);
                return Results.Ok(new PagedResponse<WorkspaceMemberResponse>(items, page, pageSize, total, totalPages));
            }).RequireAuthorization();
        }
    }
}

public static class ChangeMemberRole
{
    public sealed record Request(string Role);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPatch("/api/v1/workspaces/{id:guid}/members/{userId:guid}", async (
                Guid id,
                Guid userId,
                Request request,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                IAuditWriter audit,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid actorId) return Results.Unauthorized();

                Membership? membership = await access.GetMembershipAsync(id, actorId, cancellationToken);
                if (membership is null) return Results.NotFound();
                if (!access.Has(membership, WorkspacePermission.MembersManage))
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot manage members.").ToProblemDetails(http), statusCode: 403);

                if (!Enum.TryParse<WorkspaceRole>(request.Role, true, out WorkspaceRole role)
                    || !Enum.IsDefined(role)
                    || role == WorkspaceRole.Owner)
                    return Results.Json(Error.Validation("invalid_role", "The role is invalid.").ToProblemDetails(http), statusCode: 400);

                WorkspaceMember? target = await db.WorkspaceMembers.FirstOrDefaultAsync(
                    member => member.WorkspaceId == id && member.UserId == userId && member.Status == WorkspaceMemberStatus.Active, cancellationToken);
                if (target is null) return Results.NotFound();
                if (target.Role == WorkspaceRole.Owner)
                    return Results.Json(Error.Conflict("final_owner", "The owner cannot be changed.").ToProblemDetails(http), statusCode: 409);
                if (userId == actorId)
                    return Results.Json(Error.Conflict("admin_guard", "You cannot change your own role.").ToProblemDetails(http), statusCode: 409);
                if (membership.Role == WorkspaceRole.Admin && target.Role == WorkspaceRole.Admin)
                    return Results.Json(Error.Forbidden("permission_denied", "Admins cannot modify other admins.").ToProblemDetails(http), statusCode: 403);

                string previous = target.Role.ToString();
                bool changed = target.ChangeRole(role, timeProvider.GetUtcNow());
                if (changed)
                {
                    audit.Workspace(id, WorkspaceAuditType.MemberRoleChanged, actorId, userId, new { from = previous, to = role.ToString() });
                    await db.SaveChangesAsync(cancellationToken);
                }

                return Results.Ok(new { userId, role = target.Role.ToString() });
            }).RequireAuthorization();
        }
    }
}

public static class RemoveMember
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/workspaces/{id:guid}/members/{userId:guid}", async (
                Guid id,
                Guid userId,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                IAuditWriter audit,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid actorId) return Results.Unauthorized();

                Membership? membership = await access.GetMembershipAsync(id, actorId, cancellationToken);
                if (membership is null) return Results.NotFound();
                if (!access.Has(membership, WorkspacePermission.MembersManage))
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot manage members.").ToProblemDetails(http), statusCode: 403);

                WorkspaceMember? target = await db.WorkspaceMembers.FirstOrDefaultAsync(
                    member => member.WorkspaceId == id && member.UserId == userId && member.Status == WorkspaceMemberStatus.Active, cancellationToken);
                if (target is null) return Results.NotFound();
                if (target.Role == WorkspaceRole.Owner)
                    return Results.Json(Error.Conflict("final_owner", "The owner cannot be removed.").ToProblemDetails(http), statusCode: 409);
                if (userId == actorId)
                    return Results.Json(Error.Conflict("admin_guard", "Use leave instead.").ToProblemDetails(http), statusCode: 409);
                if (membership.Role == WorkspaceRole.Admin && target.Role == WorkspaceRole.Admin)
                    return Results.Json(Error.Forbidden("permission_denied", "Admins cannot remove other admins.").ToProblemDetails(http), statusCode: 403);

                DateTimeOffset now = timeProvider.GetUtcNow();
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                target.Remove(actorId, now);
                await db.Database.ExecuteSqlRawAsync(
                    """
                    UPDATE app.todo_assignees SET unassigned_at={0}, unassigned_by_user_id={1}
                        WHERE workspace_id={2} AND assignee_user_id={3} AND unassigned_at IS NULL;
                    DELETE FROM app.todo_watchers w USING app.todo_items t
                        WHERE w.todo_id=t.id AND t.workspace_id={2} AND w.user_id={3};
                    UPDATE app.reminders SET status='Cancelled', updated_at={0}
                        WHERE workspace_id={2} AND recipient_user_id={3} AND status IN ('Scheduled','Processing');
                    """,
                    new object[] { now, actorId, id, userId }, cancellationToken);
                audit.Workspace(id, WorkspaceAuditType.MemberRemoved, actorId, userId);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}

public static class LeaveWorkspace
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/workspaces/{id:guid}/leave", async (
                Guid id,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                IAuditWriter audit,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                Membership? membership = await access.GetMembershipAsync(id, userId, cancellationToken);
                if (membership is null) return Results.NotFound();
                if (membership.Role == WorkspaceRole.Owner)
                    return Results.Json(Error.Conflict("owner_must_transfer", "Transfer ownership before leaving.").ToProblemDetails(http), statusCode: 409);

                WorkspaceMember? member = await db.WorkspaceMembers.FirstOrDefaultAsync(
                    row => row.WorkspaceId == id && row.UserId == userId && row.Status == WorkspaceMemberStatus.Active, cancellationToken);
                if (member is null) return Results.NotFound();

                DateTimeOffset now = timeProvider.GetUtcNow();
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                member.Leave(now);
                await db.Database.ExecuteSqlRawAsync(
                    """
                    UPDATE app.todo_assignees SET unassigned_at={0}, unassigned_by_user_id=NULL
                        WHERE workspace_id={1} AND assignee_user_id={2} AND unassigned_at IS NULL;
                    DELETE FROM app.todo_watchers w USING app.todo_items t
                        WHERE w.todo_id=t.id AND t.workspace_id={1} AND w.user_id={2};
                    UPDATE app.reminders SET status='Cancelled', updated_at={0}
                        WHERE workspace_id={1} AND recipient_user_id={2} AND status IN ('Scheduled','Processing');
                    """,
                    new object[] { now, id, userId }, cancellationToken);
                audit.Workspace(id, WorkspaceAuditType.MemberLeft, userId, userId);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}
