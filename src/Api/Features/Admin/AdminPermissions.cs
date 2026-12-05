using Api.Common.Http;
using Api.Domain.Identity;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Infrastructure.Security;
using Api.Services;
using Api.Services.Identity;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Admin;

public sealed record PermissionDefinitionResponse(
    string Name,
    string Category,
    string Description,
    int SortOrder);

public sealed record PermissionAssignmentResponse(string Role, string[] Permissions);

public sealed record UserPermissionResponse(
    Guid UserId,
    string[] Roles,
    string[] DirectPermissions,
    string[] EffectivePermissions);

public sealed record ReplacePermissionsRequest(string[]? Permissions);

/// <summary>
/// One global catalogue for permission claims, assignable to Identity roles and
/// users. The existing role and workspace slices keep working; this is the
/// central place to add or remove a claim without introducing another enum.
/// </summary>
public static class AdminPermissions
{
    public static void MapPermissions(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/admin/permissions", ListDefinitionsAsync).RequireAuthorization();
        app.MapGet("/api/v1/admin/roles/{role}/permissions", GetRoleAsync).RequireAuthorization();
        app.MapPut("/api/v1/admin/roles/{role}/permissions", ReplaceRoleAsync).RequireAuthorization();
        app.MapGet("/api/v1/admin/users/{id:guid}/permissions", GetUserAsync).RequireAuthorization();
        app.MapPut("/api/v1/admin/users/{id:guid}/permissions", ReplaceUserAsync).RequireAuthorization();
    }

    private static async Task<IResult> ListDefinitionsAsync(
        IPermissionStore permissions,
        ICurrentUser current,
        IGlobalRoleGuard guard,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        if (!CanView(current, guard))
        {
            return Forbidden(http, "You cannot view the permission catalogue.");
        }

        IReadOnlyList<PermissionDefinition> definitions =
            await permissions.GetDefinitionsAsync(cancellationToken);
        return Results.Ok(definitions.Select(item => new PermissionDefinitionResponse(
            item.Name,
            item.Category,
            item.Description,
            item.SortOrder)));
    }

    private static async Task<IResult> GetRoleAsync(
        string role,
        IPermissionStore permissions,
        ICurrentUser current,
        IGlobalRoleGuard guard,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        if (!CanView(current, guard))
        {
            return Forbidden(http, "You cannot view role permissions.");
        }

        IReadOnlyList<string> assigned = await permissions.GetRolePermissionsAsync(role, cancellationToken);
        return Results.Ok(new PermissionAssignmentResponse(role, assigned.ToArray()));
    }

    private static async Task<IResult> ReplaceRoleAsync(
        string role,
        ReplacePermissionsRequest request,
        IPermissionStore permissions,
        ICurrentUser current,
        IGlobalRoleGuard guard,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        if (!CanManage(current, guard))
        {
            return Forbidden(http, "You cannot manage role permissions.");
        }

        ErrorOr<IReadOnlyList<string>> result = await permissions.ReplaceRolePermissionsAsync(
            role,
            request.Permissions ?? [],
            cancellationToken);
        return result.IsError
            ? Results.Json(
                result.Errors.ToProblemDetails(http),
                statusCode: result.FirstError.ToStatusCode())
            : Results.Ok(new PermissionAssignmentResponse(role, result.Value.ToArray()));
    }

    private static async Task<IResult> GetUserAsync(
        Guid id,
        IPermissionStore permissions,
        UserManager<TodoIdentityUser> users,
        ICurrentUser current,
        IGlobalRoleGuard guard,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        if (!CanView(current, guard))
        {
            return Forbidden(http, "You cannot view user permissions.");
        }

        TodoIdentityUser? user = await users.FindByIdAsync(id.ToString());
        if (user is null)
        {
            return Results.NotFound();
        }

        IList<string> roles = await users.GetRolesAsync(user);
        IReadOnlyList<string> direct = await permissions.GetDirectUserPermissionsAsync(
            id,
            cancellationToken);
        IReadOnlyList<string> effective = await permissions.GetEffectivePermissionsAsync(
            id,
            cancellationToken);

        return Results.Ok(new UserPermissionResponse(
            id,
            roles.ToArray(),
            direct.ToArray(),
            effective.ToArray()));
    }

    private static async Task<IResult> ReplaceUserAsync(
        Guid id,
        ReplacePermissionsRequest request,
        IPermissionStore permissions,
        UserManager<TodoIdentityUser> users,
        ICurrentUser current,
        IGlobalRoleGuard guard,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        if (!CanManage(current, guard))
        {
            return Forbidden(http, "You cannot manage user permissions.");
        }

        if (current.UserId == id)
        {
            return Results.Json(
                Error.Conflict("admin_guard", "You cannot change your own direct permissions.")
                    .ToProblemDetails(http),
                statusCode: 409);
        }

        TodoIdentityUser? user = await users.FindByIdAsync(id.ToString());
        if (user is null)
        {
            return Results.NotFound();
        }

        ErrorOr<IReadOnlyList<string>> result = await permissions.ReplaceUserPermissionsAsync(
            id,
            request.Permissions ?? [],
            cancellationToken);
        if (result.IsError)
        {
            return Results.Json(
                result.Errors.ToProblemDetails(http),
                statusCode: result.FirstError.ToStatusCode());
        }

        IList<string> roles = await users.GetRolesAsync(user);
        IReadOnlyList<string> effective = await permissions.GetEffectivePermissionsAsync(
            id,
            cancellationToken);
        return Results.Ok(new UserPermissionResponse(
            id,
            roles.ToArray(),
            result.Value.ToArray(),
            effective.ToArray()));
    }

    private static bool CanView(ICurrentUser current, IGlobalRoleGuard guard) =>
        guard.IsSupportAdmin(current)
        || current.HasPermission(PermissionNames.PlatformPermissionsView)
        || current.HasPermission(PermissionNames.PlatformPermissionsManage);

    private static bool CanManage(ICurrentUser current, IGlobalRoleGuard guard) =>
        current.HasPermission(PermissionNames.PlatformPermissionsManage)
        || (guard.IsPlatformAdmin(current) && guard.HasMfa(current));

    private static IResult Forbidden(HttpContext http, string detail) =>
        Results.Json(
            Error.Forbidden("permission_denied", detail).ToProblemDetails(http),
            statusCode: 403);
}
