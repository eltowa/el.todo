using Api.Common.Http;
using Api.Common.Paging;

using Api.Domain.Todos;
using Api.Infrastructure.Persistence;
using Api.Services;

using Microsoft.EntityFrameworkCore;

namespace Api.Features.Collaboration.Activity;

public sealed record ActivityActor(Guid? Id, string DisplayName);

public sealed record ActivityResponse(Guid Id, string Type, ActivityActor Actor, string Data, DateTimeOffset OccurredAt);

public static class GetTodoActivity
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/todos/{id:guid}/activity", async (
                Guid id,
                AppDbContext db,
                ITodoAccess access,
                ICurrentUser current,
                HttpContext http,
                int page = 1,
                int pageSize = 25) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                TodoItem? todo = await db.TodoItems.AsNoTracking().FirstOrDefaultAsync(row => row.Id == id, http.RequestAborted);
                if (todo is null) return Results.NotFound();
                TodoAccessResult accessResult = await access.GetAsync(todo, userId, http.RequestAborted);
                if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();

                IQueryable<ActivityResponse> projected =
                    from activity in db.TodoActivities.AsNoTracking()
                    join actor in db.Users.AsNoTracking() on activity.ActorUserId equals actor.Id into actors
                    from actor in actors.DefaultIfEmpty()
                    where activity.TodoId == id
                    orderby activity.OccurredAt, activity.Id
                    select new ActivityResponse(
                        activity.Id,
                        activity.ActivityType.ToString(),
                        new ActivityActor(activity.ActorUserId, actor == null ? "Deleted user" : actor.DisplayName),
                        activity.Data,
                        activity.OccurredAt);

                int total = await projected.CountAsync(http.RequestAborted);
                List<ActivityResponse> items = await projected.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(http.RequestAborted);
                int totalPages = (int)Math.Ceiling(total / (double)pageSize);
                return Results.Ok(new PagedResponse<ActivityResponse>(items, page, pageSize, total, totalPages));
            }).RequireAuthorization();
        }
    }
}
