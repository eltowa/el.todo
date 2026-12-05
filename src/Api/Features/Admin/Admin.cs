using Api.Common.Http;
using Api.Common.Paging;

using Api.Domain.Identity;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Infrastructure.Security;
using Api.Services;
using Api.Services.Identity;
using Api.Services.Workspaces;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Admin;

public sealed record AdminUserRow(Guid Id, string Email, string DisplayName, string Status, DateTimeOffset CreatedAt);

public static class AdminUsers
{
    public static void MapAdmin(this IEndpointRouteBuilder app)
    {
        app.MapPermissions();
        app.MapGet("/api/v1/admin/users", SearchAsync).RequireAuthorization();
        app.MapGet("/api/v1/admin/users/{id:guid}", DetailsAsync).RequireAuthorization();
        app.MapPost("/api/v1/admin/users/{id:guid}/disable", DisableAsync).RequireAuthorization();
        app.MapPost("/api/v1/admin/users/{id:guid}/reactivate", ReactivateAsync).RequireAuthorization();
        app.MapPut("/api/v1/admin/users/{id:guid}/roles", AssignRolesAsync).RequireAuthorization();
        app.MapGet("/api/v1/admin/audit-events", AuditAsync).RequireAuthorization();
        app.MapGet("/api/v1/admin/email-deliveries", EmailDeliveriesAsync).RequireAuthorization();
        app.MapGet("/api/v1/workspaces/{id:guid}/audit-events", WorkspaceAuditAsync).RequireAuthorization();
    }

    private static async Task<IResult> SearchAsync(
        AppDbContext db,
        ICurrentUser current,
        IGlobalRoleGuard guard,
        HttpContext http,
        string? q = null,
        string? status = null,
        string? role = null,
        int page = 1,
        int pageSize = 25)
    {
        if (!guard.IsSupportAdmin(current))
            return Problem(http, Error.Forbidden("permission_denied", "Administrator role required."));

        IQueryable<TodoIdentityUser> query = db.Users.AsNoTracking().Where(user => user.Status != "Deleted");
        if (!string.IsNullOrWhiteSpace(q))
        {
            string pattern = "%" + q.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            query = query.Where(user => EF.Functions.ILike(user.Email!, pattern) || EF.Functions.ILike(user.DisplayName, pattern));
        }
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(user => user.Status == status);

        IQueryable<AdminUserRow> projected = query
            .OrderByDescending(user => user.CreatedAt).ThenBy(user => user.Id)
            .Select(user => new AdminUserRow(user.Id, user.Email ?? string.Empty, user.DisplayName, user.Status, user.CreatedAt));
        int total = await projected.CountAsync(http.RequestAborted);
        List<AdminUserRow> items = await projected.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(http.RequestAborted);
        return Results.Ok(new PagedResponse<AdminUserRow>(items, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize)));
    }

    private static async Task<IResult> DetailsAsync(
        Guid id,
        AppDbContext db,
        UserManager<TodoIdentityUser> users,
        ICurrentUser current,
        IGlobalRoleGuard guard,
        HttpContext http)
    {
        if (!guard.IsSupportAdmin(current))
            return Problem(http, Error.Forbidden("permission_denied", "Administrator role required."));

        TodoIdentityUser? user = await db.Users.AsNoTracking().FirstOrDefaultAsync(row => row.Id == id, http.RequestAborted);
        if (user is null) return Results.NotFound();
        IList<string> roles = await users.GetRolesAsync(user);
        int sessionCount = await db.UserSessions.AsNoTracking().CountAsync(s => s.UserId == id && s.RevokedAt == null, http.RequestAborted);
        int workspaceCount = await db.WorkspaceMembers.AsNoTracking().CountAsync(m => m.UserId == id && m.Status == Api.Domain.Workspaces.WorkspaceMemberStatus.Active, http.RequestAborted);
        return Results.Ok(new
        {
            user.Id,
            email = user.Email,
            user.DisplayName,
            user.Status,
            user.EmailConfirmed,
            mfaEnabled = user.TwoFactorEnabled,
            roles,
            sessionCount,
            workspaceCount
        });
    }

    private static async Task<IResult> DisableAsync(
        Guid id,
        DisableRequest request,
        AppDbContext db,
        UserManager<TodoIdentityUser> users,
        ISessionService sessions,
        ICurrentUser current,
        IGlobalRoleGuard guard,
        IAuditWriter audit,
        IAntiforgery antiforgery,
        HttpContext http,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
        if (csrf is not null) return csrf;
        if (!guard.IsPlatformAdmin(current) || !guard.HasMfa(current))
            return Problem(http, Error.Forbidden("mfa_required_for_role", "Platform administrator with MFA required."));
        if (current.UserId == id)
            return Problem(http, Error.Conflict("admin_guard", "You cannot disable your own account."));
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 500)
            return Problem(http, Error.Validation("reason_required", "A reason is required."));

        TodoIdentityUser? user = await users.FindByIdAsync(id.ToString());
        if (user is null) return Results.NotFound();
        if (user.Status == "Disabled") return Results.NoContent();

        IList<string> roles = await users.GetRolesAsync(user);
        if (roles.Contains("PlatformAdministrator", StringComparer.Ordinal))
        {
            int activeAdmins = await CountActivePlatformAdminsAsync(db, cancellationToken);
            if (activeAdmins <= 1)
                return Problem(http, Error.Conflict("admin_guard", "The last platform administrator cannot be disabled."));
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        user.Disable(request.Reason, current.UserId, now);
        await users.UpdateAsync(user);
        await sessions.RevokeAllAsync(id, null, "AdminDisabled", now, cancellationToken);
        audit.Security(SecurityAuditType.AccountDisabled, current.UserId, id, new { reason = request.Reason });
        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ReactivateAsync(
        Guid id,
        AppDbContext db,
        UserManager<TodoIdentityUser> users,
        ICurrentUser current,
        IGlobalRoleGuard guard,
        IAuditWriter audit,
        IAntiforgery antiforgery,
        HttpContext http,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
        if (csrf is not null) return csrf;
        if (!guard.IsPlatformAdmin(current) || !guard.HasMfa(current))
            return Problem(http, Error.Forbidden("mfa_required_for_role", "Platform administrator with MFA required."));

        TodoIdentityUser? user = await users.FindByIdAsync(id.ToString());
        if (user is null) return Results.NotFound();
        if (user.Status == "PendingDeletion")
            return Problem(http, Error.Conflict("admin_guard", "Cancel deletion before reactivating."));
        if (!user.Reactivate(timeProvider.GetUtcNow())) return Results.NoContent();

        await users.UpdateAsync(user);
        audit.Security(SecurityAuditType.AccountReactivated, current.UserId, id);
        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> AssignRolesAsync(
        Guid id,
        RolesRequest request,
        AppDbContext db,
        UserManager<TodoIdentityUser> users,
        ICurrentUser current,
        IGlobalRoleGuard guard,
        IAuditWriter audit,
        IAntiforgery antiforgery,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
        if (csrf is not null) return csrf;
        if (!guard.IsPlatformAdmin(current) || !guard.HasMfa(current))
            return Problem(http, Error.Forbidden("mfa_required_for_role", "Platform administrator with MFA required."));
        if (current.UserId == id)
            return Problem(http, Error.Conflict("admin_guard", "You cannot change your own roles."));

        string[] roles = (request.Roles ?? []).Distinct().ToArray();
        string[] known = ["StandardUser", "SupportAdministrator", "PlatformAdministrator"];
        if (roles.Any(role => !known.Contains(role, StringComparer.Ordinal)) || !roles.Contains("StandardUser"))
            return Problem(http, Error.Validation("invalid_role", "The role set is invalid."));
        foreach (string role in roles)
        {
            if (!current.GlobalRoles.Contains(role, StringComparer.Ordinal))
                return Problem(http, Error.Conflict("privilege_escalation", "You cannot grant a role you do not hold."));
        }

        TodoIdentityUser? user = await users.FindByIdAsync(id.ToString());
        if (user is null) return Results.NotFound();
        IList<string> existing = await users.GetRolesAsync(user);
        bool removingLastAdmin = existing.Contains("PlatformAdministrator", StringComparer.Ordinal)
            && !roles.Contains("PlatformAdministrator", StringComparer.Ordinal)
            && await CountActivePlatformAdminsAsync(db, cancellationToken) <= 1;
        if (removingLastAdmin)
            return Problem(http, Error.Conflict("admin_guard", "The last platform administrator cannot be removed."));

        await users.RemoveFromRolesAsync(user, existing.Except(roles).ToArray());
        await users.AddToRolesAsync(user, roles.Except(existing).ToArray());
        audit.Security(SecurityAuditType.GlobalRoleAssigned, current.UserId, id, new { roles });
        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> AuditAsync(
        AppDbContext db,
        ICurrentUser current,
        IGlobalRoleGuard guard,
        HttpContext http,
        string? type = null,
        Guid? actorUserId = null,
        Guid? subjectUserId = null,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        int page = 1,
        int pageSize = 25)
    {
        if (!guard.IsSupportAdmin(current))
            return Problem(http, Error.Forbidden("permission_denied", "Administrator role required."));

        IQueryable<SecurityAuditEvent> query = db.SecurityAuditEvents.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(type)) query = query.Where(e => e.EventType == type);
        if (actorUserId is Guid actor) query = query.Where(e => e.ActorUserId == actor);
        if (subjectUserId is Guid subject) query = query.Where(e => e.SubjectUserId == subject);
        if (from is DateTimeOffset start) query = query.Where(e => e.OccurredAt >= start);
        if (to is DateTimeOffset end) query = query.Where(e => e.OccurredAt <= end);

        int total = await query.CountAsync(http.RequestAborted);
        List<object> items = await query.OrderByDescending(e => e.OccurredAt).ThenBy(e => e.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(e => (object)new { e.Id, e.OccurredAt, e.EventType, e.ActorUserId, e.SubjectUserId, e.CorrelationId, e.Data })
            .ToListAsync(http.RequestAborted);
        return Results.Ok(new PagedResponse<object>(items, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize)));
    }

    private static async Task<IResult> EmailDeliveriesAsync(
        AppDbContext db,
        ICurrentUser current,
        IGlobalRoleGuard guard,
        HttpContext http,
        string? status = null,
        string? templateKey = null,
        int page = 1,
        int pageSize = 25)
    {
        if (!guard.IsSupportAdmin(current))
            return Problem(http, Error.Forbidden("permission_denied", "Administrator role required."));

        IQueryable<Api.Domain.Notifications.EmailDelivery> query = db.EmailDeliveries.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<Api.Domain.Notifications.EmailDeliveryStatus>(status, true, out var parsed))
            query = query.Where(d => d.Status == parsed);
        if (!string.IsNullOrWhiteSpace(templateKey)) query = query.Where(d => d.TemplateKey == templateKey);

        int total = await query.CountAsync(http.RequestAborted);
        List<object> items = await query.OrderByDescending(d => d.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(d => (object)new
            {
                d.Id,
                toAddress = Mask(d.ToAddress),
                d.TemplateKey,
                status = d.Status.ToString(),
                d.AttemptCount,
                d.NextAttemptAt,
                d.LastError,
                d.CreatedAt,
                d.SentAt,
                d.CompletedAt
            })
            .ToListAsync(http.RequestAborted);
        return Results.Ok(new PagedResponse<object>(items, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize)));
    }

    private static async Task<IResult> WorkspaceAuditAsync(
        Guid id,
        AppDbContext db,
        IWorkspaceAccess access,
        ICurrentUser current,
        HttpContext http,
        string? type = null,
        int page = 1,
        int pageSize = 25)
    {
        if (current.UserId is not Guid userId) return Results.Unauthorized();
        Membership? membership = await access.GetMembershipAsync(id, userId, http.RequestAborted);
        if (membership is null) return Results.NotFound();
        if (membership.Role is not (Api.Domain.Workspaces.WorkspaceRole.Owner or Api.Domain.Workspaces.WorkspaceRole.Admin))
            return Problem(http, Error.Forbidden("permission_denied", "Owner or admin role required."));

        IQueryable<Api.Domain.Workspaces.WorkspaceAuditEvent> query = db.WorkspaceAuditEvents.AsNoTracking().Where(e => e.WorkspaceId == id);
        if (!string.IsNullOrWhiteSpace(type)) query = query.Where(e => e.EventType == type);
        int total = await query.CountAsync(http.RequestAborted);
        List<object> items = await query.OrderByDescending(e => e.OccurredAt).ThenBy(e => e.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(e => (object)new { e.Id, e.OccurredAt, e.EventType, e.ActorUserId, e.SubjectUserId, e.Data })
            .ToListAsync(http.RequestAborted);
        return Results.Ok(new PagedResponse<object>(items, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize)));
    }

    private static async Task<int> CountActivePlatformAdminsAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var adminRoleId = await db.Roles.AsNoTracking().Where(r => r.Name == "PlatformAdministrator").Select(r => r.Id).FirstOrDefaultAsync(cancellationToken);
        if (adminRoleId == Guid.Empty) return 0;
        return await db.UserRoles.AsNoTracking().CountAsync(ur => ur.RoleId == adminRoleId, cancellationToken);
    }

    private static string Mask(string address)
    {
        int at = address.IndexOf('@');
        return at <= 0 ? "***" : address[..1] + "***" + address[at..];
    }

    private static IResult Problem(HttpContext http, Error error) =>
        Results.Json(error.ToProblemDetails(http), statusCode: error.ToStatusCode());

    public sealed record DisableRequest(string Reason);
    public sealed record RolesRequest(string[]? Roles);
}
