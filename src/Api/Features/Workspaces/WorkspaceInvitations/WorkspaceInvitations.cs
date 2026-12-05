using System.Text;

using Api.Common.Http;
using Api.Common.Paging;

using Api.Domain.Workspaces;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Infrastructure.Workspaces;
using Api.Services;
using Api.Services.Notifications;
using Api.Services.Workspaces;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Workspaces.WorkspaceInvitations;

public sealed record InvitationResponse(
    Guid Id,
    string Email,
    string Role,
    string Status,
    DateTimeOffset ExpiresAt,
    DateTimeOffset CreatedAt);

public static class InviteMember
{
    public sealed record Request(string Email, string Role);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/workspaces/{id:guid}/invitations", async (
                Guid id,
                Request request,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                IAuditWriter audit,
                IEmailQueue emailQueue,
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
                if (!access.Has(membership, WorkspacePermission.MembersInvite))
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot invite members.").ToProblemDetails(http), statusCode: 403);
                if (membership.WorkspaceStatus == WorkspaceStatus.Archived)
                    return Results.Json(Error.Conflict("workspace_archived", "The workspace is archived.").ToProblemDetails(http), statusCode: 409);

                if (!Enum.TryParse<WorkspaceRole>(request.Role, true, out WorkspaceRole role)
                    || !Enum.IsDefined(role)
                    || role == WorkspaceRole.Owner)
                    return Results.Json(Error.Validation("invalid_role", "The role is invalid.").ToProblemDetails(http), statusCode: 400);
                if (membership.Role == WorkspaceRole.Admin && role == WorkspaceRole.Admin)
                    return Results.Json(Error.Validation("invalid_role", "Admins can only invite members or guests.").ToProblemDetails(http), statusCode: 400);

                string email = request.Email.Trim().ToLowerInvariant();
                if (email.Length is < 3 or > 254)
                    return Results.Json(Error.Validation("validation_failed", "The email is invalid.").ToProblemDetails(http), statusCode: 400);

                string normalized = email.ToUpperInvariant();
                bool alreadyMember = await (
                    from member in db.WorkspaceMembers.AsNoTracking()
                    join user in db.Users.AsNoTracking() on member.UserId equals user.Id
                    where member.WorkspaceId == id
                        && member.Status == WorkspaceMemberStatus.Active
                        && user.NormalizedEmail == normalized
                    select member.Id).AnyAsync(cancellationToken);
                if (alreadyMember)
                    return Results.Json(Error.Conflict("duplicate_membership", "The user is already a member.").ToProblemDetails(http), statusCode: 409);

                bool pending = await db.WorkspaceInvitations.AsNoTracking().AnyAsync(
                    invitation => invitation.WorkspaceId == id
                        && invitation.EmailNormalized == email
                        && invitation.Status == InvitationStatus.Pending,
                    cancellationToken);
                if (pending)
                    return Results.Json(Error.Conflict("invitation_already_pending", "An invitation is already pending.").ToProblemDetails(http), statusCode: 409);

                DateTimeOffset now = timeProvider.GetUtcNow();
                string token = InvitationTokenService.GenerateToken();
                byte[] hash = InvitationTokenService.Hash(token);
                ErrorOr<WorkspaceInvitation> created = WorkspaceInvitation.Create(id, email, role, hash, now.AddDays(7), actorId, now);
                if (created.IsError)
                    return Results.Json(created.Errors.ToProblemDetails(http), statusCode: created.FirstError.ToStatusCode());

                WorkspaceInvitation invitation = created.Value;
                db.WorkspaceInvitations.Add(invitation);
                audit.Workspace(id, WorkspaceAuditType.MemberInvited, actorId, null, new { email, role = role.ToString() });
                emailQueue.Enqueue(new EmailMessage(null, null, email, "WorkspaceInvitation", "en", "You are invited", Encoding.UTF8.GetBytes(token)));
                await db.SaveChangesAsync(cancellationToken);

                return Results.Created($"/api/v1/workspaces/{id}/invitations/{invitation.Id}",
                    new InvitationResponse(invitation.Id, invitation.EmailNormalized, invitation.Role.ToString(), invitation.Status.ToString(), invitation.ExpiresAt, invitation.CreatedAt));
            }).RequireAuthorization();
        }
    }
}

public static class GetInvitations
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/workspaces/{id:guid}/invitations", async (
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
                if (membership is null || !access.Has(membership, WorkspacePermission.MembersInvite)) return Results.NotFound();

                IQueryable<InvitationResponse> projected =
                    from invitation in db.WorkspaceInvitations.AsNoTracking()
                    where invitation.WorkspaceId == id
                    orderby invitation.CreatedAt descending, invitation.Id
                    select new InvitationResponse(invitation.Id, invitation.EmailNormalized, invitation.Role.ToString(), invitation.Status.ToString(), invitation.ExpiresAt, invitation.CreatedAt);

                int total = await projected.CountAsync(http.RequestAborted);
                List<InvitationResponse> items = await projected.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(http.RequestAborted);
                int totalPages = (int)Math.Ceiling(total / (double)pageSize);
                return Results.Ok(new PagedResponse<InvitationResponse>(items, page, pageSize, total, totalPages));
            }).RequireAuthorization();
        }
    }
}

public static class CancelInvitation
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/workspaces/{id:guid}/invitations/{invId:guid}", async (
                Guid id,
                Guid invId,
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
                if (membership is null || !access.Has(membership, WorkspacePermission.MembersInvite)) return Results.NotFound();

                WorkspaceInvitation? invitation = await db.WorkspaceInvitations.FirstOrDefaultAsync(
                    row => row.Id == invId && row.WorkspaceId == id, cancellationToken);
                if (invitation is null) return Results.NotFound();
                if (invitation.Status != InvitationStatus.Pending)
                    return Results.Json(Error.Conflict("not_pending", "The invitation is not pending.").ToProblemDetails(http), statusCode: 409);

                invitation.Cancel(timeProvider.GetUtcNow());
                audit.Workspace(id, WorkspaceAuditType.InvitationCancelled, actorId, null);
                await db.SaveChangesAsync(cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}

public static class ResendInvitation
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/workspaces/{id:guid}/invitations/{invId:guid}/resend", async (
                Guid id,
                Guid invId,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                IAuditWriter audit,
                IEmailQueue emailQueue,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid actorId) return Results.Unauthorized();

                Membership? membership = await access.GetMembershipAsync(id, actorId, cancellationToken);
                if (membership is null || !access.Has(membership, WorkspacePermission.MembersInvite)) return Results.NotFound();

                WorkspaceInvitation? invitation = await db.WorkspaceInvitations.FirstOrDefaultAsync(
                    row => row.Id == invId && row.WorkspaceId == id, cancellationToken);
                if (invitation is null) return Results.NotFound();
                if (invitation.Status != InvitationStatus.Pending)
                    return Results.Json(Error.Conflict("not_pending", "The invitation is not pending.").ToProblemDetails(http), statusCode: 409);

                DateTimeOffset now = timeProvider.GetUtcNow();
                if (now >= invitation.ExpiresAt)
                    return Results.Json(Error.Conflict("invitation_expired", "The invitation has expired.").ToProblemDetails(http), statusCode: 409);

                string token = InvitationTokenService.GenerateToken();
                invitation.Resend(InvitationTokenService.Hash(token), now.AddDays(7), now);
                audit.Workspace(id, WorkspaceAuditType.InvitationResent, actorId, null);
                emailQueue.Enqueue(new EmailMessage(null, null, invitation.EmailNormalized, "WorkspaceInvitation", "en", "You are invited", Encoding.UTF8.GetBytes(token)));
                await db.SaveChangesAsync(cancellationToken);
                return Results.Accepted();
            }).RequireAuthorization();
        }
    }
}

public static class GetMyInvitations
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/me/invitations", async (
                AppDbContext db,
                ICurrentUser current,
                HttpContext http) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                string? email = current.Email?.Trim().ToLowerInvariant();
                if (string.IsNullOrEmpty(email)) return Results.Ok(Array.Empty<InvitationResponse>());

                List<InvitationResponse> items = await db.WorkspaceInvitations.AsNoTracking()
                    .Where(invitation => invitation.EmailNormalized == email && invitation.Status == InvitationStatus.Pending)
                    .OrderByDescending(invitation => invitation.CreatedAt)
                    .Select(invitation => new InvitationResponse(invitation.Id, invitation.EmailNormalized, invitation.Role.ToString(), invitation.Status.ToString(), invitation.ExpiresAt, invitation.CreatedAt))
                    .ToListAsync(http.RequestAborted);
                return Results.Ok(items);
            }).RequireAuthorization();
        }
    }
}

public static class PreviewInvitation
{
    public sealed record Request(string Token);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/invitations/preview", async (
                Request request,
                AppDbContext db,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                byte[] hash = InvitationTokenService.Hash(request.Token);
                WorkspaceInvitation? invitation = await db.WorkspaceInvitations.AsNoTracking()
                    .FirstOrDefaultAsync(row => row.TokenHash == hash, cancellationToken);
                if (invitation is null)
                    return Results.Json(Error.NotFound("invitation_not_found", "The invitation was not found.").ToProblemDetails(http), statusCode: 404);
                if (invitation.Status != InvitationStatus.Pending || timeProvider.GetUtcNow() >= invitation.ExpiresAt)
                    return Results.Json(Error.Custom(410, "invitation_expired", "The invitation is no longer available.").ToProblemDetails(http), statusCode: 410);

                Workspace? workspace = await db.Workspaces.AsNoTracking().FirstOrDefaultAsync(row => row.Id == invitation.WorkspaceId, cancellationToken);
                return Results.Ok(new
                {
                    workspaceName = workspace?.Name,
                    role = invitation.Role.ToString(),
                    emailMasked = Mask(invitation.EmailNormalized)
                });
            }).AllowAnonymous();
        }

        private static string Mask(string email)
        {
            int at = email.IndexOf('@');
            if (at <= 0) return "***";
            return email[..1] + "***" + email[at..];
        }
    }
}

public static class AcceptInvitation
{
    public sealed record Request(string Token);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/invitations/accept", async (
                Request request,
                AppDbContext db,
                UserManager<TodoIdentityUser> users,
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

                TodoIdentityUser? user = await users.FindByIdAsync(userId.ToString());
                if (user is null) return Results.Unauthorized();
                if (!user.EmailConfirmed)
                    return Results.Json(Error.Forbidden("email_not_confirmed", "Confirm your email first.").ToProblemDetails(http), statusCode: 403);

                byte[] hash = InvitationTokenService.Hash(request.Token);
                WorkspaceInvitation? invitation = await db.WorkspaceInvitations.FirstOrDefaultAsync(
                    row => row.TokenHash == hash, cancellationToken);
                if (invitation is null)
                    return Results.Json(Error.NotFound("invitation_not_found", "The invitation was not found.").ToProblemDetails(http), statusCode: 404);

                string normalizedEmail = (user.Email ?? string.Empty).Trim().ToLowerInvariant();
                if (!string.Equals(invitation.EmailNormalized, normalizedEmail, StringComparison.Ordinal))
                    return Results.Json(Error.Forbidden("email_mismatch", "The invitation is for another address.").ToProblemDetails(http), statusCode: 403);

                DateTimeOffset now = timeProvider.GetUtcNow();
                if (invitation.Status == InvitationStatus.Accepted)
                    return Results.Ok(new { workspaceId = invitation.WorkspaceId });
                if (invitation.Status == InvitationStatus.Pending && now >= invitation.ExpiresAt)
                    return Results.Json(Error.Custom(410, "invitation_expired", "The invitation has expired.").ToProblemDetails(http), statusCode: 410);
                if (invitation.Status != InvitationStatus.Pending)
                    return Results.Json(Error.Custom(410, "invitation_unavailable", "The invitation is no longer available.").ToProblemDetails(http), statusCode: 410);

                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                invitation.Accept(userId, now);
                bool alreadyMember = await db.WorkspaceMembers.AnyAsync(
                    member => member.WorkspaceId == invitation.WorkspaceId
                        && member.UserId == userId
                        && member.Status == WorkspaceMemberStatus.Active,
                    cancellationToken);
                if (!alreadyMember)
                {
                    ErrorOr<WorkspaceMember> member = WorkspaceMember.Create(invitation.WorkspaceId, userId, invitation.Role, now);
                    if (!member.IsError)
                        db.WorkspaceMembers.Add(member.Value);
                }

                audit.Workspace(invitation.WorkspaceId, WorkspaceAuditType.InvitationAccepted, userId, userId);
                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                }
                catch (DbUpdateException)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Results.Ok(new { workspaceId = invitation.WorkspaceId });
                }

                return Results.Ok(new { workspaceId = invitation.WorkspaceId });
            }).RequireAuthorization();
        }
    }
}

public static class RejectInvitation
{
    public sealed record Request(string Token);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/invitations/reject", async (
                Request request,
                AppDbContext db,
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

                byte[] hash = InvitationTokenService.Hash(request.Token);
                WorkspaceInvitation? invitation = await db.WorkspaceInvitations.FirstOrDefaultAsync(
                    row => row.TokenHash == hash, cancellationToken);
                if (invitation is null)
                    return Results.Json(Error.NotFound("invitation_not_found", "The invitation was not found.").ToProblemDetails(http), statusCode: 404);

                string normalizedEmail = (current.Email ?? string.Empty).Trim().ToLowerInvariant();
                if (!string.Equals(invitation.EmailNormalized, normalizedEmail, StringComparison.Ordinal))
                    return Results.Json(Error.Forbidden("email_mismatch", "The invitation is for another address.").ToProblemDetails(http), statusCode: 403);

                if (invitation.Status == InvitationStatus.Rejected)
                    return Results.NoContent();
                if (invitation.Status != InvitationStatus.Pending)
                    return Results.Json(Error.Custom(410, "invitation_unavailable", "The invitation is no longer available.").ToProblemDetails(http), statusCode: 410);

                invitation.Reject(timeProvider.GetUtcNow());
                audit.Workspace(invitation.WorkspaceId, WorkspaceAuditType.InvitationRejected, userId, userId);
                await db.SaveChangesAsync(cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}
