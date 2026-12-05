using Api.Common.Http;

using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Workspaces;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Workspaces.WorkspaceAccessControl;

internal static class AccessControlSupport
{
    /// <summary>Parses permission names, rejecting unknown values.</summary>
    public static bool TryParsePermissions(
        IReadOnlyList<string>? names,
        out List<WorkspacePermission> permissions,
        out Error? error)
    {
        permissions = [];
        error = null;
        foreach (string name in names ?? [])
        {
            if (!Enum.TryParse(name, ignoreCase: false, out WorkspacePermission permission)
                || !Enum.IsDefined(permission))
            {
                error = Error.Validation("role_permission_invalid", $"Unknown permission '{name}'.");
                return false;
            }

            permissions.Add(permission);
        }

        return true;
    }

    /// <summary>
    /// The actor must already hold every permission they hand out, so a role or
    /// grant can never escalate beyond the actor's own rights. Owners hold all.
    /// </summary>
    public static WorkspacePermission? FirstPermissionActorLacks(
        IWorkspaceAccess access,
        Membership membership,
        IReadOnlyList<WorkspacePermission> permissions)
    {
        foreach (WorkspacePermission permission in permissions)
        {
            if (!access.Has(membership, permission))
            {
                return permission;
            }
        }

        return null;
    }

    public static IResult? Escalation(IWorkspaceAccess access, Membership membership, IReadOnlyList<WorkspacePermission> permissions, HttpContext http)
    {
        WorkspacePermission? lacking = FirstPermissionActorLacks(access, membership, permissions);
        return lacking is null
            ? null
            : Results.Json(
                Error.Forbidden("permission_escalation", $"You cannot grant '{lacking}' because you do not hold it.").ToProblemDetails(http),
                statusCode: 403);
    }

    public static async Task<WorkspaceMember?> ActiveMemberAsync(AppDbContext db, Guid workspaceId, Guid userId, CancellationToken ct) =>
        await db.WorkspaceMembers.FirstOrDefaultAsync(
            member => member.WorkspaceId == workspaceId && member.UserId == userId && member.Status == WorkspaceMemberStatus.Active,
            ct);
}

public static class ListWorkspaceRoles
{
    public sealed record BuiltInRoleResponse(string Role, string[] Permissions);

    public sealed record CustomRoleResponse(Guid Id, string Name, string? Description, string[] Permissions, bool IsSystem, uint Version);

    public sealed record Response(BuiltInRoleResponse[] BuiltIn, CustomRoleResponse[] Custom);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/workspaces/{id:guid}/roles", async (
                Guid id,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                HttpContext http) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                Membership? membership = await access.GetMembershipAsync(id, userId, http.RequestAborted);
                if (membership is null) return Results.NotFound();
                if (!access.Has(membership, WorkspacePermission.MembersView))
                {
                    return Results.Json(
                        Error.Forbidden("permission_denied", "You cannot view roles.").ToProblemDetails(http),
                        statusCode: 403);
                }

                BuiltInRoleResponse[] builtIn = Enum.GetValues<WorkspaceRole>()
                    .Select(role => new BuiltInRoleResponse(
                        role.ToString(),
                        Enum.GetValues<WorkspacePermission>()
                            .Where(permission => RolePermissions.Has(role, permission))
                            .Select(permission => permission.ToString())
                            .ToArray()))
                    .ToArray();

                CustomRoleResponse[] custom = await db.WorkspaceCustomRoles
                    .AsNoTracking()
                    .Where(role => role.WorkspaceId == id)
                    .OrderBy(role => role.Name)
                    .Select(role => new CustomRoleResponse(
                        role.Id,
                        role.Name,
                        role.Description,
                        role.Permissions.ToArray(),
                        role.IsSystem,
                        role.Version))
                    .ToArrayAsync(http.RequestAborted);

                return Results.Ok(new Response(builtIn, custom));
            }).RequireAuthorization();
        }
    }
}

public static class CreateWorkspaceRole
{
    public sealed record Request(string Name, string? Description, string[]? Permissions);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/workspaces/{id:guid}/roles", async (
                Guid id,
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
                        Error.Forbidden("permission_denied", "You cannot manage roles.").ToProblemDetails(http),
                        statusCode: 403);
                }

                if (!AccessControlSupport.TryParsePermissions(request.Permissions, out List<WorkspacePermission> permissions, out Error? parseError))
                {
                    return Results.Json(parseError!.Value.ToProblemDetails(http), statusCode: 400);
                }

                IResult? escalation = AccessControlSupport.Escalation(access, membership, permissions, http);
                if (escalation is not null) return escalation;

                if (await db.WorkspaceCustomRoles.AnyAsync(role => role.WorkspaceId == id && role.Name == request.Name, cancellationToken))
                {
                    return Results.Json(
                        Error.Conflict("role_name_taken", "A role with that name already exists.").ToProblemDetails(http),
                        statusCode: 409);
                }

                ErrorOr<WorkspaceCustomRole> created = WorkspaceCustomRole.Create(
                    id, request.Name, request.Description, permissions.Select(permission => permission.ToString()), timeProvider.GetUtcNow());
                if (created.IsError)
                {
                    return Results.Json(created.Errors.ToProblemDetails(http), statusCode: created.FirstError.ToStatusCode());
                }

                db.WorkspaceCustomRoles.Add(created.Value);
                audit.Workspace(id, WorkspaceAuditType.RoleCreated, actorId, null, new { name = created.Value.Name });
                await db.SaveChangesAsync(cancellationToken);

                WorkspaceCustomRole role = created.Value;
                return Results.Created(
                    $"/api/v1/workspaces/{id}/roles/{role.Id}",
                    new { role.Id, role.Name, role.Description, role.Permissions, role.IsSystem, role.Version });
            }).RequireAuthorization();
        }
    }
}

public static class UpdateWorkspaceRole
{
    public sealed record Request(string Name, string? Description, string[]? Permissions);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPatch("/api/v1/workspaces/{id:guid}/roles/{roleId:guid}", async (
                Guid id,
                Guid roleId,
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
                        Error.Forbidden("permission_denied", "You cannot manage roles.").ToProblemDetails(http),
                        statusCode: 403);
                }

                WorkspaceCustomRole? role = await db.WorkspaceCustomRoles.FirstOrDefaultAsync(
                    row => row.Id == roleId && row.WorkspaceId == id, cancellationToken);
                if (role is null) return Results.NotFound();

                if (!AccessControlSupport.TryParsePermissions(request.Permissions, out List<WorkspacePermission> permissions, out Error? parseError))
                {
                    return Results.Json(parseError!.Value.ToProblemDetails(http), statusCode: 400);
                }

                IResult? escalation = AccessControlSupport.Escalation(access, membership, permissions, http);
                if (escalation is not null) return escalation;

                if (await db.WorkspaceCustomRoles.AnyAsync(
                        other => other.WorkspaceId == id && other.Id != roleId && other.Name == request.Name, cancellationToken))
                {
                    return Results.Json(
                        Error.Conflict("role_name_taken", "A role with that name already exists.").ToProblemDetails(http),
                        statusCode: 409);
                }

                bool changed = role.Update(
                    request.Name, request.Description, permissions.Select(permission => permission.ToString()), timeProvider.GetUtcNow());
                if (changed)
                {
                    audit.Workspace(id, WorkspaceAuditType.RoleUpdated, actorId, null, new { name = role.Name });
                    await db.SaveChangesAsync(cancellationToken);
                }

                http.Response.Headers.ETag = $@"W/""{role.Version}""";
                return Results.Ok(new { role.Id, role.Name, role.Description, role.Permissions, role.IsSystem, role.Version });
            }).RequireAuthorization();
        }
    }
}

public static class DeleteWorkspaceRole
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/workspaces/{id:guid}/roles/{roleId:guid}", async (
                Guid id,
                Guid roleId,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                IAuditWriter audit,
                IAntiforgery antiforgery,
                HttpContext http,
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
                        Error.Forbidden("permission_denied", "You cannot manage roles.").ToProblemDetails(http),
                        statusCode: 403);
                }

                WorkspaceCustomRole? role = await db.WorkspaceCustomRoles.FirstOrDefaultAsync(
                    row => row.Id == roleId && row.WorkspaceId == id, cancellationToken);
                if (role is null) return Results.NotFound();

                bool assigned = await db.WorkspaceMembers.AnyAsync(
                    member => member.CustomRoleId == roleId && member.Status == WorkspaceMemberStatus.Active, cancellationToken);
                if (assigned)
                {
                    return Results.Json(
                        Error.Conflict("role_in_use", "Reassign members before deleting this role.").ToProblemDetails(http),
                        statusCode: 409);
                }

                db.WorkspaceCustomRoles.Remove(role);
                audit.Workspace(id, WorkspaceAuditType.RoleDeleted, actorId, null, new { name = role.Name });
                await db.SaveChangesAsync(cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}
