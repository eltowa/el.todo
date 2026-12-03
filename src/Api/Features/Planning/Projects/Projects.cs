using Api.Common.Http;
using Api.Common.Paging;

using Api.Domain.Planning;
using Api.Domain.Workspaces;
using Api.Features.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Workspaces;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Planning.Projects;

public sealed record ProjectResponse(
    Guid Id,
    Guid WorkspaceId,
    string Name,
    string? Description,
    string Status,
    Guid? LeadUserId,
    DateOnly? TargetDate,
    string? Color,
    int TodoCount,
    int CompletedCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    uint Version);

internal static class ProjectSupport
{
    public static bool TryParseStatus(string? value, out ProjectStatus status) =>
        Enum.TryParse(value, ignoreCase: true, out status);

    public static async Task<ProjectResponse?> ToResponseAsync(AppDbContext db, Project project, CancellationToken ct)
    {
        var counts = await db.TodoItems.AsNoTracking()
            .Where(todo => todo.ProjectId == project.Id)
            .GroupBy(_ => 1)
            .Select(group => new
            {
                Total = group.Count(),
                Completed = group.Count(todo => todo.Status == Api.Domain.Todos.TodoStatus.Completed)
            })
            .FirstOrDefaultAsync(ct);

        return new ProjectResponse(
            project.Id, project.WorkspaceId, project.Name, project.Description, project.Status.ToString(),
            project.LeadUserId, project.TargetDate, project.Color,
            counts?.Total ?? 0, counts?.Completed ?? 0,
            project.CreatedAt, project.UpdatedAt, project.Version);
    }
}

public static class CreateProject
{
    public sealed record Request(string Name, string? Description, string? Status, Guid? LeadUserId, DateOnly? TargetDate, string? Color);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/workspaces/{id:guid}/projects", async (
                Guid id,
                Request request,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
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
                if (!access.Has(membership, WorkspacePermission.TodoCreate))
                {
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot create projects.").ToProblemDetails(http), statusCode: 403);
                }

                ProjectStatus status = ProjectStatus.Planned;
                if (request.Status is not null && !ProjectSupport.TryParseStatus(request.Status, out status))
                {
                    return Results.Json(Error.Validation("project_status_invalid", "Unknown project status.").ToProblemDetails(http), statusCode: 400);
                }

                ErrorOr<Project> created = Project.Create(
                    id, request.Name, request.Description, status, request.LeadUserId, request.TargetDate, request.Color, timeProvider.GetUtcNow());
                if (created.IsError)
                {
                    return Results.Json(created.Errors.ToProblemDetails(http), statusCode: created.FirstError.ToStatusCode());
                }

                db.Projects.Add(created.Value);
                await db.SaveChangesAsync(cancellationToken);
                return Results.Created($"/api/v1/workspaces/{id}/projects/{created.Value.Id}", await ProjectSupport.ToResponseAsync(db, created.Value, cancellationToken));
            }).RequireAuthorization();
        }
    }
}

public static class ListProjects
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/workspaces/{id:guid}/projects", async (
                Guid id,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                HttpContext http,
                string? status,
                int page = 1,
                int pageSize = 25) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                Membership? membership = await access.GetMembershipAsync(id, userId, http.RequestAborted);
                if (membership is null) return Results.NotFound();
                if (!access.Has(membership, WorkspacePermission.TodoView))
                {
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot view projects.").ToProblemDetails(http), statusCode: 403);
                }

                IQueryable<Project> query = db.Projects.AsNoTracking().Where(project => project.WorkspaceId == id);
                if (status is not null && ProjectSupport.TryParseStatus(status, out ProjectStatus parsed))
                {
                    query = query.Where(project => project.Status == parsed);
                }

                int total = await query.CountAsync(http.RequestAborted);
                Project[] projects = await query
                    .OrderBy(project => project.Status)
                    .ThenBy(project => project.Name)
                    .Skip((page - 1) * pageSize).Take(pageSize)
                    .ToArrayAsync(http.RequestAborted);

                var items = new List<ProjectResponse>(projects.Length);
                foreach (Project project in projects)
                {
                    items.Add((await ProjectSupport.ToResponseAsync(db, project, http.RequestAborted))!);
                }

                int totalPages = (int)Math.Ceiling(total / (double)pageSize);
                return Results.Ok(new PagedResponse<ProjectResponse>(items, page, pageSize, total, totalPages));
            }).RequireAuthorization();
        }
    }
}

public static class GetProject
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/workspaces/{id:guid}/projects/{projectId:guid}", async (
                Guid id,
                Guid projectId,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                HttpContext http) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                Membership? membership = await access.GetMembershipAsync(id, userId, http.RequestAborted);
                if (membership is null) return Results.NotFound();
                if (!access.Has(membership, WorkspacePermission.TodoView))
                {
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot view projects.").ToProblemDetails(http), statusCode: 403);
                }

                Project? project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(
                    row => row.Id == projectId && row.WorkspaceId == id, http.RequestAborted);
                if (project is null) return Results.NotFound();

                http.Response.Headers.ETag = $@"W/""{project.Version}""";
                return Results.Ok(await ProjectSupport.ToResponseAsync(db, project, http.RequestAborted));
            }).RequireAuthorization();
        }
    }
}

public static class UpdateProject
{
    public sealed record Request(string Name, string? Description, string? Status, Guid? LeadUserId, DateOnly? TargetDate, string? Color);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPatch("/api/v1/workspaces/{id:guid}/projects/{projectId:guid}", async (
                Guid id,
                Guid projectId,
                Request request,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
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
                if (!access.Has(membership, WorkspacePermission.TodoUpdate))
                {
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot update projects.").ToProblemDetails(http), statusCode: 403);
                }

                Project? project = await db.Projects.FirstOrDefaultAsync(
                    row => row.Id == projectId && row.WorkspaceId == id, cancellationToken);
                if (project is null) return Results.NotFound();

                ProjectStatus status = project.Status;
                if (request.Status is not null && !ProjectSupport.TryParseStatus(request.Status, out status))
                {
                    return Results.Json(Error.Validation("project_status_invalid", "Unknown project status.").ToProblemDetails(http), statusCode: 400);
                }

                try
                {
                    project.Update(request.Name, request.Description, status, request.LeadUserId, request.TargetDate, request.Color, timeProvider.GetUtcNow());
                }
                catch (InvalidOperationException exception)
                {
                    return Results.Json(Error.Validation(exception.Message, "The project update is invalid.").ToProblemDetails(http), statusCode: 400);
                }

                await db.SaveChangesAsync(cancellationToken);
                http.Response.Headers.ETag = $@"W/""{project.Version}""";
                return Results.Ok(await ProjectSupport.ToResponseAsync(db, project, cancellationToken));
            }).RequireAuthorization();
        }
    }
}

public static class DeleteProject
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/workspaces/{id:guid}/projects/{projectId:guid}", async (
                Guid id,
                Guid projectId,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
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
                if (!access.Has(membership, WorkspacePermission.TodoDelete))
                {
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot delete projects.").ToProblemDetails(http), statusCode: 403);
                }

                Project? project = await db.Projects.FirstOrDefaultAsync(
                    row => row.Id == projectId && row.WorkspaceId == id, cancellationToken);
                if (project is null) return Results.NotFound();

                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                project.SoftDelete(timeProvider.GetUtcNow());
                await db.TodoItems
                    .Where(todo => todo.ProjectId == projectId)
                    .ExecuteUpdateAsync(setter => setter
                        .SetProperty(todo => todo.ProjectId, (Guid?)null)
                        .SetProperty(todo => todo.MilestoneId, (Guid?)null), cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}
