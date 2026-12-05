using Api.Common.Http;

using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Workspaces;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Workspaces.WorkspaceAccessControl;

public static class GetMemberPermissions
{
    public sealed record GrantResponse(string Permission, string Effect);

    public sealed record Response(Guid UserId, string Role, Guid? CustomRoleId, string[] EffectivePermissions, GrantResponse[] Grants);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/workspaces/{id:guid}/members/{userId:guid}/permissions", async (
                Guid id,
                Guid userId,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                HttpContext http) =>
            {
                if (current.UserId is not Guid actorId) return Results.Unauthorized();
                Membership? membership = await access.GetMembershipAsync(id, actorId, http.RequestAborted);
                if (membership is null) return Results.NotFound();
                if (!access.Has(membership, WorkspacePermission.MembersView))
                {
                    return Results.Json(
                        Error.Forbidden("permission_denied", "You cannot view member permissions.").ToProblemDetails(http),
                        statusCode: 403);
                }

                WorkspaceMember? member = await AccessControlSupport.ActiveMemberAsync(db, id, userId, http.RequestAborted);
                if (member is null) return Results.NotFound();

                Membership target = new(
                    id,
                    userId,
                    member.Role,
                    IsActive: true,
                    WorkspaceStatus.Active,
                    member.CustomRoleId,
                    await ResolveCustomPermissionsAsync(db, member.CustomRoleId, http.RequestAborted),
                    await ResolveGrantsAsync(db, id, userId, http.RequestAborted));

                string[] effective = EffectivePermissions
                    .ResolveAll(target.Role, target.CustomRolePermissions ?? [], target.Grants ?? new Dictionary<WorkspacePermission, GrantEffect>())
                    .Select(permission => permission.ToString())
                    .OrderBy(name => name, StringComparer.Ordinal)
                    .ToArray();

                GrantResponse[] grants = (target.Grants ?? new Dictionary<WorkspacePermission, GrantEffect>())
                    .Select(pair => new GrantResponse(pair.Key.ToString(), pair.Value.ToString()))
                    .OrderBy(grant => grant.Permission, StringComparer.Ordinal)
                    .ToArray();

                return Results.Ok(new Response(userId, member.Role.ToString(), member.CustomRoleId, effective, grants));
            }).RequireAuthorization();
        }
    }

    internal static async Task<IReadOnlyCollection<WorkspacePermission>> ResolveCustomPermissionsAsync(
        AppDbContext db, Guid? customRoleId, CancellationToken ct)
    {
        if (customRoleId is not Guid roleId) return [];

        List<string> names = await db.WorkspaceCustomRoles.AsNoTracking()
            .Where(role => role.Id == roleId)
            .Select(role => role.Permissions)
            .FirstOrDefaultAsync(ct) ?? [];

        var permissions = new List<WorkspacePermission>(names.Count);
        foreach (string name in names)
        {
            if (Enum.TryParse(name, ignoreCase: false, out WorkspacePermission permission)
                && Enum.IsDefined(permission))
            {
                permissions.Add(permission);
            }
        }

        return permissions;
    }

    internal static async Task<IReadOnlyDictionary<WorkspacePermission, GrantEffect>> ResolveGrantsAsync(
        AppDbContext db, Guid workspaceId, Guid userId, CancellationToken ct) =>
        await db.WorkspaceMemberGrants.AsNoTracking()
            .Where(grant => grant.WorkspaceId == workspaceId && grant.MemberUserId == userId)
            .ToDictionaryAsync(grant => grant.Permission, grant => grant.Effect, ct);
}

public static class AssignMemberRole
{
    public sealed record Request(string Role, Guid? CustomRoleId);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPut("/api/v1/workspaces/{id:guid}/members/{userId:guid}/role", async (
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
                {
                    return Results.Json(
                        Error.Forbidden("permission_denied", "You cannot manage members.").ToProblemDetails(http),
                        statusCode: 403);
                }

                if (!Enum.TryParse<WorkspaceRole>(request.Role, ignoreCase: true, out WorkspaceRole role)
                    || !Enum.IsDefined(role)
                    || role == WorkspaceRole.Owner)
                {
                    return Results.Json(
                        Error.Validation("invalid_role", "The role is invalid.").ToProblemDetails(http),
                        statusCode: 400);
                }

                WorkspaceMember? target = await AccessControlSupport.ActiveMemberAsync(db, id, userId, cancellationToken);
                if (target is null) return Results.NotFound();
                if (target.Role == WorkspaceRole.Owner)
                {
                    return Results.Json(
                        Error.Conflict("final_owner", "The owner cannot be changed.").ToProblemDetails(http),
                        statusCode: 409);
                }

                if (userId == actorId)
                {
                    return Results.Json(
                        Error.Conflict("admin_guard", "You cannot change your own role.").ToProblemDetails(http),
                        statusCode: 409);
                }

                if (membership.Role == WorkspaceRole.Admin && target.Role == WorkspaceRole.Admin)
                {
                    return Results.Json(
                        Error.Forbidden("permission_denied", "Admins cannot modify other admins.").ToProblemDetails(http),
                        statusCode: 403);
                }

                WorkspaceCustomRole? customRole = null;
                if (request.CustomRoleId is Guid customRoleId)
                {
                    customRole = await db.WorkspaceCustomRoles.FirstOrDefaultAsync(
                        row => row.Id == customRoleId && row.WorkspaceId == id, cancellationToken);
                    if (customRole is null)
                    {
                        return Results.Json(
                            Error.Validation("custom_role_invalid", "The custom role does not belong to this workspace.").ToProblemDetails(http),
                            statusCode: 400);
                    }
                }

                DateTimeOffset now = timeProvider.GetUtcNow();
                string previousRole = target.Role.ToString();
                Guid? previousCustom = target.CustomRoleId;

                bool roleChanged = target.Role != role && target.ChangeRole(role, now);
                bool customChanged = target.AssignCustomRole(customRole?.Id, now);

                if (roleChanged || customChanged)
                {
                    audit.Workspace(id, WorkspaceAuditType.MemberRoleChanged, actorId, userId, new
                    {
                        from = previousRole,
                        to = role.ToString(),
                        customRoleId = customRole?.Id,
                        previousCustomRoleId = previousCustom
                    });
                    await db.SaveChangesAsync(cancellationToken);
                }

                return Results.Ok(new { userId, role = target.Role.ToString(), customRoleId = target.CustomRoleId });
            }).RequireAuthorization();
        }
    }
}

public static class ReplaceMemberGrants
{
    public sealed record GrantInput(string Permission, string Effect);

    public sealed record Request(GrantInput[]? Grants);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPut("/api/v1/workspaces/{id:guid}/members/{userId:guid}/grants", async (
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
                {
                    return Results.Json(
                        Error.Forbidden("permission_denied", "You cannot manage member grants.").ToProblemDetails(http),
                        statusCode: 403);
                }

                WorkspaceMember? target = await AccessControlSupport.ActiveMemberAsync(db, id, userId, cancellationToken);
                if (target is null) return Results.NotFound();
                if (target.Role == WorkspaceRole.Owner)
                {
                    return Results.Json(
                        Error.Conflict("final_owner", "The owner's permissions cannot be overridden.").ToProblemDetails(http),
                        statusCode: 409);
                }

                var parsed = new List<(WorkspacePermission Permission, GrantEffect Effect)>();
                var seen = new HashSet<WorkspacePermission>();
                foreach (GrantInput grant in request.Grants ?? [])
                {
                    if (!Enum.TryParse(grant.Permission, ignoreCase: false, out WorkspacePermission permission)
                        || !Enum.IsDefined(permission))
                    {
                        return Results.Json(
                            Error.Validation("grant_permission_invalid", $"Unknown permission '{grant.Permission}'.").ToProblemDetails(http),
                            statusCode: 400);
                    }

                    if (!Enum.TryParse(grant.Effect, ignoreCase: false, out GrantEffect effect)
                        || !Enum.IsDefined(effect))
                    {
                        return Results.Json(
                            Error.Validation("grant_effect_invalid", "Effect must be Grant or Deny.").ToProblemDetails(http),
                            statusCode: 400);
                    }

                    if (!seen.Add(permission))
                    {
                        return Results.Json(
                            Error.Validation("grant_duplicate", $"Permission '{permission}' appears more than once.").ToProblemDetails(http),
                            statusCode: 400);
                    }

                    parsed.Add((permission, effect));
                }

                IResult? escalation = AccessControlSupport.Escalation(
                    access, membership, parsed.Select(item => item.Permission).ToList(), http);
                if (escalation is not null) return escalation;

                DateTimeOffset now = timeProvider.GetUtcNow();
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                await db.WorkspaceMemberGrants
                    .Where(grant => grant.WorkspaceId == id && grant.MemberUserId == userId)
                    .ExecuteDeleteAsync(cancellationToken);

                foreach ((WorkspacePermission permission, GrantEffect effect) in parsed)
                {
                    ErrorOr<WorkspaceMemberGrant> created = WorkspaceMemberGrant.Create(id, userId, permission, effect, actorId, now);
                    if (!created.IsError)
                    {
                        db.WorkspaceMemberGrants.Add(created.Value);
                    }
                }

                audit.Workspace(id, WorkspaceAuditType.MemberGrantsChanged, actorId, userId, new { count = parsed.Count });
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return Results.Ok(new
                {
                    userId,
                    grants = parsed.Select(item => new { permission = item.Permission.ToString(), effect = item.Effect.ToString() })
                });
            }).RequireAuthorization();
        }
    }
}
