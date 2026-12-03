using Api.Common.Http;

using Api.Domain.Planning;
using Api.Domain.Todos;
using Api.Features.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Planning.TodoPlanning;

/// <summary>
/// Assigns a todo to a project, milestone and cycle, and sets its estimate.
/// Kept separate from UpdateTodo so the core merge-patch endpoint stays unchanged.
/// </summary>
public static class SetTodoPlanning
{
    public sealed class Request
    {
        private Guid? _projectId;
        private Guid? _milestoneId;
        private Guid? _cycleId;
        private int? _estimate;

        public Guid? ProjectId
        {
            get => _projectId;
            set { _projectId = value; ProjectIdSet = true; }
        }
        public Guid? MilestoneId
        {
            get => _milestoneId;
            set { _milestoneId = value; MilestoneIdSet = true; }
        }
        public Guid? CycleId
        {
            get => _cycleId;
            set { _cycleId = value; CycleIdSet = true; }
        }
        public int? Estimate
        {
            get => _estimate;
            set { _estimate = value; EstimateSet = true; }
        }

        [System.Text.Json.Serialization.JsonIgnore] public bool ProjectIdSet { get; private set; }
        [System.Text.Json.Serialization.JsonIgnore] public bool MilestoneIdSet { get; private set; }
        [System.Text.Json.Serialization.JsonIgnore] public bool CycleIdSet { get; private set; }
        [System.Text.Json.Serialization.JsonIgnore] public bool EstimateSet { get; private set; }
    }

    public sealed record Response(
        Guid Id,
        Guid? ProjectId,
        Guid? MilestoneId,
        Guid? CycleId,
        int? Estimate,
        DateTimeOffset UpdatedAt,
        uint Version);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPatch("/api/v1/todos/{id:guid}/planning", async (
                Guid id,
                Request request,
                AppDbContext db,
                ITodoAccess access,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (todo is null) return Results.NotFound();

                TodoAccessResult accessResult = await access.GetAsync(todo, userId, cancellationToken);
                if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();
                if (accessResult.Edit != AccessDecision.Allowed)
                {
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot edit this todo.").ToProblemDetails(http), statusCode: 403);
                }

                if (todo.WorkspaceId is null && (request.ProjectIdSet || request.MilestoneIdSet || request.CycleIdSet))
                {
                    return Results.Json(Error.Validation("planning_requires_workspace", "Projects, milestones and cycles require a workspace todo.").ToProblemDetails(http), statusCode: 400);
                }

                Guid? projectId = request.ProjectIdSet ? request.ProjectId : todo.ProjectId;
                Guid? milestoneId = request.MilestoneIdSet ? request.MilestoneId : todo.MilestoneId;

                if (request.ProjectIdSet && request.ProjectId is Guid newProjectId)
                {
                    bool projectExists = await db.Projects.AnyAsync(
                        project => project.Id == newProjectId && project.WorkspaceId == todo.WorkspaceId, cancellationToken);
                    if (!projectExists) return Results.NotFound();
                }
                else if (request.ProjectIdSet && request.ProjectId is null)
                {
                    projectId = null;
                    milestoneId = null; // a milestone cannot survive without its project
                }

                if (request.MilestoneIdSet && request.MilestoneId is Guid newMilestoneId)
                {
                    bool milestoneExists = await db.ProjectMilestones.AnyAsync(
                        milestone => milestone.Id == newMilestoneId && milestone.WorkspaceId == todo.WorkspaceId, cancellationToken);
                    if (!milestoneExists) return Results.NotFound();
                    if (projectId is null)
                    {
                        projectId = await db.ProjectMilestones.AsNoTracking()
                            .Where(milestone => milestone.Id == newMilestoneId)
                            .Select(milestone => (Guid?)milestone.ProjectId)
                            .FirstAsync(cancellationToken);
                    }
                }

                if (request.CycleIdSet && request.CycleId is Guid newCycleId)
                {
                    bool cycleExists = await db.Cycles.AnyAsync(
                        cycle => cycle.Id == newCycleId && cycle.WorkspaceId == todo.WorkspaceId, cancellationToken);
                    if (!cycleExists) return Results.NotFound();
                }

                if (request.EstimateSet && request.Estimate is < 0 or > 100)
                {
                    return Results.Json(Error.Validation("todo_estimate_invalid", "Estimate must be between 0 and 100.").ToProblemDetails(http), statusCode: 400);
                }

                DateTimeOffset now = timeProvider.GetUtcNow();
                todo.SetProject(projectId, now);
                todo.SetMilestone(milestoneId, now);
                if (request.CycleIdSet) todo.SetCycle(request.CycleId, now);
                if (request.EstimateSet) todo.SetEstimate(request.Estimate, now);

                await db.SaveChangesAsync(cancellationToken);
                http.Response.Headers.ETag = $@"W/""{todo.Version}""";
                return Results.Ok(new Response(todo.Id, todo.ProjectId, todo.MilestoneId, todo.CycleId, todo.Estimate, todo.UpdatedAt, todo.Version));
            }).RequireAuthorization();
        }
    }
}
