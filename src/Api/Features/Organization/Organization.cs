using Api.Common.Http;
using Api.Common.Paging;

using Api.Domain.Organization;
using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Workspaces;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Organization;

public sealed record OrganizationResponse(Guid Id, string Name, string Scope, Guid? WorkspaceId, string? Color, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, uint Version);

public static class Categories
{
    public sealed record CreateRequest(string Name, Guid? WorkspaceId, string? Color);

    public sealed class CreateEndpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/categories", async (
                CreateRequest request,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                IAuditWriter audit,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgeryBridge.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                ErrorOr<ScopeResolution> scope = await ScopeHelper.ResolveScopeAsync(db, access, userId, request.WorkspaceId, cancellationToken);
                if (scope.IsError)
                    return Results.Json(scope.Errors.ToProblemDetails(http), statusCode: scope.FirstError.ToStatusCode());
                ScopeResolution resolved = scope.Value;

                int count = await CountAsync(db, resolved, cancellationToken);
                if (count >= 100)
                    return Results.Json(Error.Conflict("category_limit_reached", "The category limit was reached.").ToProblemDetails(http), statusCode: 409);

                string trimmed = request.Name?.Trim() ?? string.Empty;
                bool duplicate = await db.Categories.AsNoTracking().AnyAsync(
                    category => category.DeletedAt == null
                        && category.Scope == resolved.Scope
                        && category.OwnerUserId == resolved.OwnerUserId
                        && category.WorkspaceId == resolved.WorkspaceId
                        && category.Name.ToLower() == trimmed.ToLower(),
                    cancellationToken);
                if (duplicate)
                    return Results.Json(Error.Conflict("duplicate_name", "The name is already used.").ToProblemDetails(http), statusCode: 409);

                DateTimeOffset now = timeProvider.GetUtcNow();
                ErrorOr<Category> created = resolved.WorkspaceId is Guid workspaceId
                    ? Category.CreateWorkspace(workspaceId, request.Name, request.Color, now)
                    : Category.CreatePersonal(userId, request.Name, request.Color, now);
                if (created.IsError)
                    return Results.Json(created.Errors.ToProblemDetails(http), statusCode: created.FirstError.ToStatusCode());

                Category category = created.Value;
                db.Categories.Add(category);
                if (resolved.WorkspaceId is Guid ws)
                    audit.Workspace(ws, WorkspaceAuditType.OrganizationChanged, userId, null, new { entity = "category", action = "created" });
                await db.SaveChangesAsync(cancellationToken);
                return Results.Created($"/api/v1/categories/{category.Id}", ToResponse(category));
            }).RequireAuthorization();
        }
    }

    public sealed class GetEndpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/categories", async (
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                HttpContext http,
                Guid? workspaceId = null,
                int page = 1,
                int pageSize = 25) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                ErrorOr<ScopeResolution> scope = await ScopeHelper.ResolveScopeAsync(db, access, userId, workspaceId, cancellationToken: http.RequestAborted);
                if (scope.IsError) return Results.Json(scope.Errors.ToProblemDetails(http), statusCode: scope.FirstError.ToStatusCode());

                IQueryable<OrganizationResponse> projected = db.Categories.AsNoTracking()
                    .Where(category => category.DeletedAt == null
                        && category.Scope == scope.Value.Scope
                        && category.OwnerUserId == scope.Value.OwnerUserId
                        && category.WorkspaceId == scope.Value.WorkspaceId)
                    .OrderBy(category => category.Name).ThenBy(category => category.Id)
                    .Select(category => new OrganizationResponse(category.Id, category.Name, category.Scope.ToString(), category.WorkspaceId, category.Color, category.CreatedAt, category.UpdatedAt, category.Version));

                int total = await projected.CountAsync(http.RequestAborted);
                List<OrganizationResponse> items = await projected.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(http.RequestAborted);
                return Results.Ok(new PagedResponse<OrganizationResponse>(items, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize)));
            }).RequireAuthorization();
        }
    }

    public sealed class UpdateEndpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPatch("/api/v1/categories/{id:guid}", async (
                Guid id,
                UpdateRequest request,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                IAuditWriter audit,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgeryBridge.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                Category? category = await db.Categories.FirstOrDefaultAsync(row => row.Id == id && row.DeletedAt == null, cancellationToken);
                if (category is null) return Results.NotFound();
                ErrorOr<bool> authorized = await ScopeHelper.AuthorizeOwnerAsync(db, access, userId, category.OwnerUserId, category.WorkspaceId, cancellationToken);
                if (authorized.IsError) return Results.Json(authorized.Errors.ToProblemDetails(http), statusCode: authorized.FirstError.ToStatusCode());

                if (!EtagHelper.TryParseEtag(http, out uint version) || category.Version != version)
                    return Results.Json(Error.Conflict("concurrency_conflict", "The category has changed.").ToProblemDetails(http), statusCode: 409);

                try
                {
                    category.Update(request.Name, request.Color, timeProvider.GetUtcNow());
                }
                catch (InvalidOperationException exception)
                {
                    return Results.Json(Error.Validation("validation_failed", exception.Message).ToProblemDetails(http), statusCode: 400);
                }

                if (category.WorkspaceId is Guid ws)
                    audit.Workspace(ws, WorkspaceAuditType.OrganizationChanged, userId, null, new { entity = "category", action = "updated" });
                await db.SaveChangesAsync(cancellationToken);
                return Results.Ok(ToResponse(category));
            }).RequireAuthorization();
        }
    }

    public sealed class DeleteEndpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/categories/{id:guid}", async (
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
                IResult? csrf = await WorkspaceAntiforgeryBridge.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                Category? category = await db.Categories.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (category is null) return Results.NotFound();
                ErrorOr<bool> authorized = await ScopeHelper.AuthorizeOwnerAsync(db, access, userId, category.OwnerUserId, category.WorkspaceId, cancellationToken);
                if (authorized.IsError) return Results.Json(authorized.Errors.ToProblemDetails(http), statusCode: authorized.FirstError.ToStatusCode());
                if (category.DeletedAt is not null) return Results.NoContent();

                DateTimeOffset now = timeProvider.GetUtcNow();
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                category.SoftDelete(now);
                await db.Database.ExecuteSqlRawAsync(
                    "UPDATE app.todo_items SET category_id=NULL WHERE category_id={0}",
                    new object[] { id }, cancellationToken);
                if (category.WorkspaceId is Guid ws)
                    audit.Workspace(ws, WorkspaceAuditType.OrganizationChanged, userId, null, new { entity = "category", action = "deleted" });
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }

    private static async Task<int> CountAsync(AppDbContext db, ScopeResolution scope, CancellationToken cancellationToken) =>
        await db.Categories.AsNoTracking().CountAsync(
            category => category.DeletedAt == null
                && category.Scope == scope.Scope
                && category.OwnerUserId == scope.OwnerUserId
                && category.WorkspaceId == scope.WorkspaceId,
            cancellationToken);

    internal static OrganizationResponse ToResponse(Category category) =>
        new(category.Id, category.Name, category.Scope.ToString(), category.WorkspaceId, category.Color, category.CreatedAt, category.UpdatedAt, category.Version);
}

public static class Tags
{
    public sealed record CreateRequest(string Name, Guid? WorkspaceId, string? Color);

    public sealed class CreateEndpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/tags", async (
                CreateRequest request,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                IAuditWriter audit,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgeryBridge.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                ErrorOr<ScopeResolution> scope = await ScopeHelper.ResolveScopeAsync(db, access, userId, request.WorkspaceId, cancellationToken);
                if (scope.IsError) return Results.Json(scope.Errors.ToProblemDetails(http), statusCode: scope.FirstError.ToStatusCode());
                ScopeResolution resolved = scope.Value;

                int count = await db.Tags.AsNoTracking().CountAsync(
                    tag => tag.DeletedAt == null && tag.Scope == resolved.Scope && tag.OwnerUserId == resolved.OwnerUserId && tag.WorkspaceId == resolved.WorkspaceId,
                    cancellationToken);
                if (count >= 200)
                    return Results.Json(Error.Conflict("tag_limit_reached", "The tag limit was reached.").ToProblemDetails(http), statusCode: 409);

                string trimmed = request.Name?.Trim() ?? string.Empty;
                bool duplicate = await db.Tags.AsNoTracking().AnyAsync(
                    tag => tag.DeletedAt == null && tag.Scope == resolved.Scope && tag.OwnerUserId == resolved.OwnerUserId
                        && tag.WorkspaceId == resolved.WorkspaceId && tag.Name.ToLower() == trimmed.ToLower(),
                    cancellationToken);
                if (duplicate)
                    return Results.Json(Error.Conflict("duplicate_name", "The name is already used.").ToProblemDetails(http), statusCode: 409);

                DateTimeOffset now = timeProvider.GetUtcNow();
                ErrorOr<Tag> created = resolved.WorkspaceId is Guid workspaceId
                    ? Tag.CreateWorkspace(workspaceId, request.Name, request.Color, now)
                    : Tag.CreatePersonal(userId, request.Name, request.Color, now);
                if (created.IsError) return Results.Json(created.Errors.ToProblemDetails(http), statusCode: created.FirstError.ToStatusCode());

                Tag tag = created.Value;
                db.Tags.Add(tag);
                if (resolved.WorkspaceId is Guid ws)
                    audit.Workspace(ws, WorkspaceAuditType.OrganizationChanged, userId, null, new { entity = "tag", action = "created" });
                await db.SaveChangesAsync(cancellationToken);
                return Results.Created($"/api/v1/tags/{tag.Id}", ToResponse(tag));
            }).RequireAuthorization();
        }
    }

    public sealed class GetEndpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/tags", async (
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                HttpContext http,
                Guid? workspaceId = null,
                int page = 1,
                int pageSize = 25) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                ErrorOr<ScopeResolution> scope = await ScopeHelper.ResolveScopeAsync(db, access, userId, workspaceId, cancellationToken: http.RequestAborted);
                if (scope.IsError) return Results.Json(scope.Errors.ToProblemDetails(http), statusCode: scope.FirstError.ToStatusCode());

                IQueryable<OrganizationResponse> projected = db.Tags.AsNoTracking()
                    .Where(tag => tag.DeletedAt == null && tag.Scope == scope.Value.Scope && tag.OwnerUserId == scope.Value.OwnerUserId && tag.WorkspaceId == scope.Value.WorkspaceId)
                    .OrderBy(tag => tag.Name).ThenBy(tag => tag.Id)
                    .Select(tag => new OrganizationResponse(tag.Id, tag.Name, tag.Scope.ToString(), tag.WorkspaceId, tag.Color, tag.CreatedAt, tag.UpdatedAt, tag.Version));

                int total = await projected.CountAsync(http.RequestAborted);
                List<OrganizationResponse> items = await projected.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(http.RequestAborted);
                return Results.Ok(new PagedResponse<OrganizationResponse>(items, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize)));
            }).RequireAuthorization();
        }
    }

    public sealed class UpdateEndpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPatch("/api/v1/tags/{id:guid}", async (
                Guid id,
                UpdateRequest request,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                IAuditWriter audit,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgeryBridge.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                Tag? tag = await db.Tags.FirstOrDefaultAsync(row => row.Id == id && row.DeletedAt == null, cancellationToken);
                if (tag is null) return Results.NotFound();
                ErrorOr<bool> authorized = await ScopeHelper.AuthorizeOwnerAsync(db, access, userId, tag.OwnerUserId, tag.WorkspaceId, cancellationToken);
                if (authorized.IsError) return Results.Json(authorized.Errors.ToProblemDetails(http), statusCode: authorized.FirstError.ToStatusCode());

                if (!EtagHelper.TryParseEtag(http, out uint version) || tag.Version != version)
                    return Results.Json(Error.Conflict("concurrency_conflict", "The tag has changed.").ToProblemDetails(http), statusCode: 409);

                try
                {
                    tag.Update(request.Name, request.Color, timeProvider.GetUtcNow());
                }
                catch (InvalidOperationException exception)
                {
                    return Results.Json(Error.Validation("validation_failed", exception.Message).ToProblemDetails(http), statusCode: 400);
                }

                if (tag.WorkspaceId is Guid ws)
                    audit.Workspace(ws, WorkspaceAuditType.OrganizationChanged, userId, null, new { entity = "tag", action = "updated" });
                await db.SaveChangesAsync(cancellationToken);
                return Results.Ok(ToResponse(tag));
            }).RequireAuthorization();
        }
    }

    public sealed class DeleteEndpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/tags/{id:guid}", async (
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
                IResult? csrf = await WorkspaceAntiforgeryBridge.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                Tag? tag = await db.Tags.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (tag is null) return Results.NotFound();
                ErrorOr<bool> authorized = await ScopeHelper.AuthorizeOwnerAsync(db, access, userId, tag.OwnerUserId, tag.WorkspaceId, cancellationToken);
                if (authorized.IsError) return Results.Json(authorized.Errors.ToProblemDetails(http), statusCode: authorized.FirstError.ToStatusCode());
                if (tag.DeletedAt is not null) return Results.NoContent();

                DateTimeOffset now = timeProvider.GetUtcNow();
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                tag.SoftDelete(now);
                await db.Database.ExecuteSqlRawAsync("DELETE FROM app.todo_tags WHERE tag_id={0}", new object[] { id }, cancellationToken);
                if (tag.WorkspaceId is Guid ws)
                    audit.Workspace(ws, WorkspaceAuditType.OrganizationChanged, userId, null, new { entity = "tag", action = "deleted" });
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }

    internal static OrganizationResponse ToResponse(Tag tag) =>
        new(tag.Id, tag.Name, tag.Scope.ToString(), tag.WorkspaceId, tag.Color, tag.CreatedAt, tag.UpdatedAt, tag.Version);
}

public sealed record UpdateRequest(string? Name, string? Color);

internal sealed record ScopeResolution(OrganizationScope Scope, Guid? OwnerUserId, Guid? WorkspaceId);

internal static class ScopeHelper
{
    public static async Task<ErrorOr<ScopeResolution>> ResolveScopeAsync(
        AppDbContext db,
        IWorkspaceAccess access,
        Guid userId,
        Guid? workspaceId,
        CancellationToken cancellationToken)
    {
        if (workspaceId is not Guid ws)
            return (new ScopeResolution(OrganizationScope.Personal, userId, null));

        Membership? membership = await access.GetMembershipAsync(ws, userId, cancellationToken);
        if (membership is null) return (Error.NotFound("not_found", "The workspace was not found."));
        if (!access.Has(membership, WorkspacePermission.OrganizationManage))
            return (Error.Forbidden("permission_denied", "You cannot manage organization data."));
        return (new ScopeResolution(OrganizationScope.Workspace, null, ws));
    }

    public static async Task<ErrorOr<bool>> AuthorizeOwnerAsync(
        AppDbContext db,
        IWorkspaceAccess access,
        Guid userId,
        Guid? ownerUserId,
        Guid? workspaceId,
        CancellationToken cancellationToken)
    {
        if (workspaceId is not Guid ws)
            return ownerUserId == userId
                ? (true)
                : (Error.NotFound("not_found", "The resource was not found."));

        Membership? membership = await access.GetMembershipAsync(ws, userId, cancellationToken);
        if (membership is null) return (Error.NotFound("not_found", "The resource was not found."));
        return access.Has(membership, WorkspacePermission.OrganizationManage)
            ? (true)
            : (Error.Forbidden("permission_denied", "You cannot manage organization data."));
    }
}


internal static class WorkspaceAntiforgeryBridge
{
    public static Task<IResult?> ValidateAsync(IAntiforgery antiforgery, HttpContext http) =>
        Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
}

internal static class EtagHelper
{
    public static bool TryParseEtag(HttpContext http, out uint version)
    {
        version = 0;
        if (!http.Request.Headers.TryGetValue("If-Match", out var ifMatch) || string.IsNullOrWhiteSpace(ifMatch.ToString()))
            return false;
        string value = ifMatch.ToString().Trim();
        if (!value.StartsWith("W/\"", StringComparison.Ordinal) || !value.EndsWith('"'))
            return false;
        return uint.TryParse(value[3..^1], out version);
    }
}
