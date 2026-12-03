using Api.Common.Http;

using Api.Domain.Planning;
using Api.Domain.Workspaces;
using Api.Features.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Workspaces;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Planning.Projects;

public sealed record MilestoneResponse(
    Guid Id,
    Guid ProjectId,
    string Name,
    string? Description,
    DateOnly? TargetDate,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    uint Version);

internal static class MilestoneSupport
{
    public static bool TryParseStatus(string? value, out MilestoneStatus status) =>
        Enum.TryParse(value, ignoreCase: true, out status);

    public static MilestoneResponse ToResponse(ProjectMilestone milestone) => new(
        milestone.Id, milestone.ProjectId, milestone.Name, milestone.Description, milestone.TargetDate,
        milestone.Status.ToString(), milestone.CreatedAt, milestone.UpdatedAt, milestone.Version);
}

public static class CreateMilestone
{
    public sealed record Request(string Name, string? Description, DateOnly? TargetDate, string? Status);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/workspaces/{id:guid}/projects/{projectId:guid}/milestones", async (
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
                if (!access.Has(membership, WorkspacePermission.TodoCreate))
                {
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot create milestones.").ToProblemDetails(http), statusCode: 403);
                }

                bool projectExists = await db.Projects.AnyAsync(
                    project => project.Id == projectId && project.WorkspaceId == id, cancellationToken);
                if (!projectExists) return Results.NotFound();

                MilestoneStatus status = MilestoneStatus.Upcoming;
                if (request.Status is not null && !MilestoneSupport.TryParseStatus(request.Status, out status))
                {
                    return Results.Json(Error.Validation("milestone_status_invalid", "Unknown milestone status.").ToProblemDetails(http), statusCode: 400);
                }

                ErrorOr<ProjectMilestone> created = ProjectMilestone.Create(
                    id, projectId, request.Name, request.Description, request.TargetDate, status, timeProvider.GetUtcNow());
                if (created.IsError)
                {
                    return Results.Json(created.Errors.ToProblemDetails(http), statusCode: created.FirstError.ToStatusCode());
                }

                db.ProjectMilestones.Add(created.Value);
                await db.SaveChangesAsync(cancellationToken);
                return Results.Created($"/api/v1/workspaces/{id}/projects/{projectId}/milestones/{created.Value.Id}", MilestoneSupport.ToResponse(created.Value));
            }).RequireAuthorization();
        }
    }
}

public static class ListMilestones
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/workspaces/{id:guid}/projects/{projectId:guid}/milestones", async (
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
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot view milestones.").ToProblemDetails(http), statusCode: 403);
                }

                MilestoneResponse[] items = await db.ProjectMilestones.AsNoTracking()
                    .Where(milestone => milestone.ProjectId == projectId && milestone.WorkspaceId == id)
                    .OrderBy(milestone => milestone.TargetDate)
                    .ThenBy(milestone => milestone.Name)
                    .Select(milestone => new MilestoneResponse(
                        milestone.Id, milestone.ProjectId, milestone.Name, milestone.Description, milestone.TargetDate,
                        milestone.Status.ToString(), milestone.CreatedAt, milestone.UpdatedAt, milestone.Version))
                    .ToArrayAsync(http.RequestAborted);

                return Results.Ok(items);
            }).RequireAuthorization();
        }
    }
}

public static class UpdateMilestone
{
    public sealed record Request(string Name, string? Description, DateOnly? TargetDate, string? Status);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPatch("/api/v1/workspaces/{id:guid}/projects/{projectId:guid}/milestones/{milestoneId:guid}", async (
                Guid id,
                Guid projectId,
                Guid milestoneId,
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
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot update milestones.").ToProblemDetails(http), statusCode: 403);
                }

                ProjectMilestone? milestone = await db.ProjectMilestones.FirstOrDefaultAsync(
                    row => row.Id == milestoneId && row.ProjectId == projectId && row.WorkspaceId == id, cancellationToken);
                if (milestone is null) return Results.NotFound();

                MilestoneStatus status = milestone.Status;
                if (request.Status is not null && !MilestoneSupport.TryParseStatus(request.Status, out status))
                {
                    return Results.Json(Error.Validation("milestone_status_invalid", "Unknown milestone status.").ToProblemDetails(http), statusCode: 400);
                }

                try
                {
                    milestone.Update(request.Name, request.Description, request.TargetDate, status, timeProvider.GetUtcNow());
                }
                catch (InvalidOperationException exception)
                {
                    return Results.Json(Error.Validation(exception.Message, "The milestone update is invalid.").ToProblemDetails(http), statusCode: 400);
                }

                await db.SaveChangesAsync(cancellationToken);
                http.Response.Headers.ETag = $@"W/""{milestone.Version}""";
                return Results.Ok(MilestoneSupport.ToResponse(milestone));
            }).RequireAuthorization();
        }
    }
}

public static class DeleteMilestone
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/workspaces/{id:guid}/projects/{projectId:guid}/milestones/{milestoneId:guid}", async (
                Guid id,
                Guid projectId,
                Guid milestoneId,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                Membership? membership = await access.GetMembershipAsync(id, userId, cancellationToken);
                if (membership is null) return Results.NotFound();
                if (!access.Has(membership, WorkspacePermission.TodoDelete))
                {
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot delete milestones.").ToProblemDetails(http), statusCode: 403);
                }

                ProjectMilestone? milestone = await db.ProjectMilestones.FirstOrDefaultAsync(
                    row => row.Id == milestoneId && row.ProjectId == projectId && row.WorkspaceId == id, cancellationToken);
                if (milestone is null) return Results.NotFound();

                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                db.ProjectMilestones.Remove(milestone);
                await db.TodoItems
                    .Where(todo => todo.MilestoneId == milestoneId)
                    .ExecuteUpdateAsync(setter => setter.SetProperty(todo => todo.MilestoneId, (Guid?)null), cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}
