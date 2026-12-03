using Api.Common.Http;
using Api.Common.Paging;
using Api.Common.Validation;
using Api.Domain.Workspaces;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Workspaces;

using ErrorOr;

using FluentValidation;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Workspaces.WorkspaceLifecycle;

public static class CreateWorkspace
{
    public sealed record Request(string Name, string? Description);

    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
            RuleFor(x => x.Description!).MaximumLength(1_000).When(x => x.Description is not null);
        }
    }

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/workspaces", async (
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

                int owned = await db.Workspaces.AsNoTracking()
                    .CountAsync(workspace => workspace.OwnerUserId == userId && workspace.Status != WorkspaceStatus.Deleted, cancellationToken);
                if (owned >= 20)
                {
                    var error = Error.Conflict("workspace_limit_reached", "You have reached the workspace limit.");
                    return Results.Json(error.ToProblemDetails(http), statusCode: 409);
                }

                DateTimeOffset now = timeProvider.GetUtcNow();
                ErrorOr<Workspace> created = Workspace.Create(userId, request.Name, request.Description, now);
                if (created.IsError)
                    return Results.Json(created.Errors.ToProblemDetails(http), statusCode: created.FirstError.ToStatusCode());
                Workspace workspace = created.Value;
                ErrorOr<WorkspaceMember> owner = WorkspaceMember.CreateOwner(workspace.Id, userId, now);
                if (owner.IsError)
                    return Results.Json(owner.Errors.ToProblemDetails(http), statusCode: owner.FirstError.ToStatusCode());

                db.Workspaces.Add(workspace);
                db.WorkspaceMembers.Add(owner.Value);
                audit.Workspace(workspace.Id, WorkspaceAuditType.WorkspaceCreated, userId, userId);
                await db.SaveChangesAsync(cancellationToken);

                http.Response.Headers.ETag = $@"W/""{workspace.Version}""";
                return Results.Created(
                    $"/api/v1/workspaces/{workspace.Id}",
                    new WorkspaceResponse(workspace.Id, workspace.Name, workspace.Description, workspace.Status.ToString(),
                        "Owner", 1, workspace.CreatedAt, workspace.UpdatedAt, workspace.Version));
            }).RequireAuthorization().AddEndpointFilter<ValidationFilter>();
        }
    }
}

public static class GetMyWorkspaces
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/workspaces", async (
                AppDbContext db,
                ICurrentUser current,
                HttpContext http,
                int page = 1,
                int pageSize = 25) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                ErrorOr<PageRequest> pageRequest = new PageRequest(page, pageSize).Validate();
                if (pageRequest.IsError)
                    return Results.Json(pageRequest.Errors.ToProblemDetails(http), statusCode: 400);

                IQueryable<WorkspaceResponse> projected =
                    from workspace in db.Workspaces.AsNoTracking()
                    join member in db.WorkspaceMembers.AsNoTracking() on workspace.Id equals member.WorkspaceId
                    where member.UserId == userId
                        && member.Status == WorkspaceMemberStatus.Active
                        && workspace.Status != WorkspaceStatus.Deleted
                    orderby workspace.CreatedAt descending, workspace.Id
                    select new WorkspaceResponse(
                        workspace.Id,
                        workspace.Name,
                        workspace.Description,
                        workspace.Status.ToString(),
                        member.Role.ToString(),
                        db.WorkspaceMembers.Count(other => other.WorkspaceId == workspace.Id && other.Status == WorkspaceMemberStatus.Active),
                        workspace.CreatedAt,
                        workspace.UpdatedAt,
                        workspace.Version);

                int total = await projected.CountAsync(http.RequestAborted);
                List<WorkspaceResponse> items = await projected
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .ToListAsync(http.RequestAborted);
                int totalPages = (int)Math.Ceiling(total / (double)pageSize);
                return Results.Ok(new PagedResponse<WorkspaceResponse>(items, page, pageSize, total, totalPages));
            }).RequireAuthorization();
        }
    }
}

public static class GetWorkspace
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/workspaces/{id:guid}", async (
                Guid id,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                HttpContext http,
                CancellationToken cancellationToken) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                Workspace? workspace = await db.Workspaces.AsNoTracking().FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (workspace is null || workspace.Status == WorkspaceStatus.Deleted) return Results.NotFound();
                Membership? membership = await access.GetMembershipAsync(id, userId, cancellationToken);
                if (membership is null) return Results.NotFound();

                int memberCount = await db.WorkspaceMembers.AsNoTracking()
                    .CountAsync(member => member.WorkspaceId == id && member.Status == WorkspaceMemberStatus.Active, cancellationToken);
                http.Response.Headers.ETag = $@"W/""{workspace.Version}""";
                return Results.Ok(new WorkspaceResponse(workspace.Id, workspace.Name, workspace.Description, workspace.Status.ToString(),
                    membership.Role.ToString(), memberCount, workspace.CreatedAt, workspace.UpdatedAt, workspace.Version));
            }).RequireAuthorization();
        }
    }
}

public static class CheckWorkspaceAccess
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/workspaces/{id:guid}/me", async (
                Guid id,
                IWorkspaceAccess access,
                ICurrentUser current,
                CancellationToken cancellationToken) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                Membership? membership = await access.GetMembershipAsync(id, userId, cancellationToken);
                if (membership is null) return Results.NotFound();

                string[] permissions = Enum.GetValues<WorkspacePermission>()
                    .Where(permission => access.Has(membership, permission))
                    .Select(permission => permission.ToString())
                    .ToArray();
                WorkspaceGrantResponse[] grants = (membership.Grants ?? new Dictionary<WorkspacePermission, GrantEffect>())
                    .Select(pair => new WorkspaceGrantResponse(pair.Key.ToString(), pair.Value.ToString()))
                    .OrderBy(grant => grant.Permission, StringComparer.Ordinal)
                    .ToArray();
                return Results.Ok(new WorkspaceAccessResponse(membership.Role.ToString(), membership.CustomRoleId, permissions, grants));
            }).RequireAuthorization();
        }
    }
}

public static class UpdateWorkspace
{
    public sealed class Request
    {
        public string? Name { get; set; }

        private string? _description;
        public string? Description
        {
            get => _description;
            set { _description = value; DescriptionSet = true; }
        }

        [System.Text.Json.Serialization.JsonIgnore] public bool DescriptionSet { get; private set; }
    }

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPatch("/api/v1/workspaces/{id:guid}", async (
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
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                if (!http.Request.Headers.TryGetValue("If-Match", out var ifMatch) || string.IsNullOrWhiteSpace(ifMatch.ToString()))
                    return Results.Json(Error.Validation("if_match_required", "The If-Match header is required.").ToProblemDetails(http), statusCode: 400);

                Workspace? workspace = await db.Workspaces.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (workspace is null || workspace.Status == WorkspaceStatus.Deleted) return Results.NotFound();
                Membership? membership = await access.GetMembershipAsync(id, userId, cancellationToken);
                if (membership is null) return Results.NotFound();
                if (workspace.Status == WorkspaceStatus.Archived)
                    return Results.Json(Error.Conflict("workspace_archived", "The workspace is archived.").ToProblemDetails(http), statusCode: 409);
                if (!access.Has(membership, WorkspacePermission.WorkspaceUpdate))
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot update this workspace.").ToProblemDetails(http), statusCode: 403);

                if (!TryParseEtag(ifMatch.ToString(), out uint version) || workspace.Version != version)
                    return Results.Json(Error.Conflict("concurrency_conflict", "The workspace has changed.").ToProblemDetails(http), statusCode: 409);

                string? name = request.Name ?? workspace.Name;
                bool changed;
                try
                {
                    changed = workspace.Update(name, request.DescriptionSet ? request.Description : workspace.Description, timeProvider.GetUtcNow());
                }
                catch (InvalidOperationException exception)
                {
                    return Results.Json(Error.Validation("validation_failed", exception.Message).ToProblemDetails(http), statusCode: 400);
                }

                if (changed)
                {
                    audit.Workspace(workspace.Id, WorkspaceAuditType.WorkspaceUpdated, userId, userId, new { fields = new[] { "name", "description" } });
                    await db.SaveChangesAsync(cancellationToken);
                }

                http.Response.Headers.ETag = $@"W/""{workspace.Version}""";
                int memberCount = await db.WorkspaceMembers.AsNoTracking()
                    .CountAsync(member => member.WorkspaceId == id && member.Status == WorkspaceMemberStatus.Active, cancellationToken);
                return Results.Ok(new WorkspaceResponse(workspace.Id, workspace.Name, workspace.Description, workspace.Status.ToString(),
                    membership.Role.ToString(), memberCount, workspace.CreatedAt, workspace.UpdatedAt, workspace.Version));
            }).RequireAuthorization();
        }
    }

    private static bool TryParseEtag(string value, out uint version)
    {
        version = 0;
        value = value.Trim();
        if (!value.StartsWith("W/\"", StringComparison.Ordinal) || !value.EndsWith('"')) return false;
        return uint.TryParse(value[3..^1], out version);
    }
}

public static class ArchiveWorkspace
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/workspaces/{id:guid}/archive", async (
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

                Workspace? workspace = await db.Workspaces.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (workspace is null || workspace.Status == WorkspaceStatus.Deleted) return Results.NotFound();
                Membership? membership = await access.GetMembershipAsync(id, userId, cancellationToken);
                if (membership is null) return Results.NotFound();
                if (membership.Role != WorkspaceRole.Owner)
                    return Results.Json(Error.Forbidden("permission_denied", "Only the owner can archive this workspace.").ToProblemDetails(http), statusCode: 403);

                if (workspace.Status != WorkspaceStatus.Archived)
                {
                    DateTimeOffset now = timeProvider.GetUtcNow();
                    await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                    workspace.Archive(now);
                    await db.Database.ExecuteSqlRawAsync(
                        "UPDATE app.reminders SET status='Skipped', updated_at={0} WHERE workspace_id={1} AND status='Scheduled'",
                        new object[] { now, id }, cancellationToken);
                    await db.Database.ExecuteSqlRawAsync(
                        "UPDATE app.recurrence_rules SET status='Paused', updated_at={0} WHERE workspace_id={1} AND status='Active'",
                        new object[] { now, id }, cancellationToken);
                    audit.Workspace(workspace.Id, WorkspaceAuditType.WorkspaceArchived, userId, userId);
                    await db.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                }

                int memberCount = await db.WorkspaceMembers.AsNoTracking()
                    .CountAsync(member => member.WorkspaceId == id && member.Status == WorkspaceMemberStatus.Active, cancellationToken);
                return Results.Ok(new WorkspaceResponse(workspace.Id, workspace.Name, workspace.Description, workspace.Status.ToString(),
                    membership.Role.ToString(), memberCount, workspace.CreatedAt, workspace.UpdatedAt, workspace.Version));
            }).RequireAuthorization();
        }
    }
}

public static class DeleteWorkspace
{
    public sealed record Request(string ConfirmName);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/workspaces/{id:guid}", async (
                Guid id,
                [Microsoft.AspNetCore.Mvc.FromBody] Request request,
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

                Workspace? workspace = await db.Workspaces.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (workspace is null) return Results.NotFound();
                Membership? membership = await access.GetMembershipAsync(id, userId, cancellationToken);
                if (workspace.Status == WorkspaceStatus.Deleted)
                    return membership is not null && membership.Role == WorkspaceRole.Owner ? Results.NoContent() : Results.NotFound();
                if (membership is null) return Results.NotFound();
                if (membership.Role != WorkspaceRole.Owner)
                    return Results.Json(Error.Forbidden("permission_denied", "Only the owner can delete this workspace.").ToProblemDetails(http), statusCode: 403);
                if (!string.Equals((request.ConfirmName ?? string.Empty).Trim(), workspace.Name.Trim(), StringComparison.Ordinal))
                    return Results.Json(Error.Validation("confirmation_mismatch", "The confirmation name does not match.").ToProblemDetails(http), statusCode: 400);

                DateTimeOffset now = timeProvider.GetUtcNow();
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                workspace.SoftDelete(now);
                await db.Database.ExecuteSqlRawAsync(
                    """
                    UPDATE app.todo_items SET deleted_at={0}, deleted_by_user_id={1} WHERE workspace_id={2} AND deleted_at IS NULL;
                    UPDATE app.reminders SET status='Cancelled', updated_at={0} WHERE workspace_id={2} AND status IN ('Scheduled','Processing');
                    UPDATE app.recurrence_rules SET status='Ended', next_occurrence_utc=NULL, updated_at={0} WHERE workspace_id={2} AND status<>'Ended';
                    UPDATE app.categories SET deleted_at={0} WHERE workspace_id={2} AND deleted_at IS NULL;
                    UPDATE app.tags SET deleted_at={0} WHERE workspace_id={2} AND deleted_at IS NULL;
                    UPDATE app.workspace_invitations SET status='Cancelled', resolved_at={0} WHERE workspace_id={2} AND status='Pending';
                    """,
                    new object[] { now, userId, id }, cancellationToken);
                audit.Workspace(workspace.Id, WorkspaceAuditType.WorkspaceDeleted, userId, userId);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}

public static class TransferOwnership
{
    public sealed record Request(Guid TargetUserId);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/workspaces/{id:guid}/transfer-ownership", async (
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
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                Workspace? workspace = await db.Workspaces.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (workspace is null || workspace.Status == WorkspaceStatus.Deleted) return Results.NotFound();
                Membership? membership = await access.GetMembershipAsync(id, userId, cancellationToken);
                if (membership is null) return Results.NotFound();
                if (membership.Role != WorkspaceRole.Owner)
                    return Results.Json(Error.Forbidden("permission_denied", "Only the owner can transfer ownership.").ToProblemDetails(http), statusCode: 403);
                if (request.TargetUserId == userId)
                    return Results.Json(Error.Conflict("same_owner", "The target is already the owner.").ToProblemDetails(http), statusCode: 409);

                WorkspaceMember? target = await db.WorkspaceMembers.FirstOrDefaultAsync(
                    member => member.WorkspaceId == id
                        && member.UserId == request.TargetUserId
                        && member.Status == WorkspaceMemberStatus.Active,
                    cancellationToken);
                if (target is null || target.Role is WorkspaceRole.Guest or WorkspaceRole.Owner)
                    return Results.Json(Error.Conflict("target_not_active_member", "The target is not an active admin or member.").ToProblemDetails(http), statusCode: 409);

                WorkspaceMember? currentOwner = await db.WorkspaceMembers.FirstOrDefaultAsync(
                    member => member.WorkspaceId == id
                        && member.UserId == userId
                        && member.Status == WorkspaceMemberStatus.Active,
                    cancellationToken);
                if (currentOwner is null)
                    return Results.NotFound();

                DateTimeOffset now = timeProvider.GetUtcNow();
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                await db.Database.ExecuteSqlRawAsync(
                    "UPDATE app.workspace_members SET role='Admin' WHERE id={0}",
                    new object[] { currentOwner.Id }, cancellationToken);
                await db.Database.ExecuteSqlRawAsync(
                    "UPDATE app.workspace_members SET role='Owner' WHERE id={0}",
                    new object[] { target.Id }, cancellationToken);
                workspace.TransferOwnership(request.TargetUserId, now);
                audit.Workspace(workspace.Id, WorkspaceAuditType.OwnershipTransferred, userId, request.TargetUserId);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                int memberCount = await db.WorkspaceMembers.AsNoTracking()
                    .CountAsync(member => member.WorkspaceId == id && member.Status == WorkspaceMemberStatus.Active, cancellationToken);
                return Results.Ok(new WorkspaceResponse(workspace.Id, workspace.Name, workspace.Description, workspace.Status.ToString(),
                    "Owner", memberCount, workspace.CreatedAt, workspace.UpdatedAt, workspace.Version));
            }).RequireAuthorization();
        }
    }
}

