using Api.Common.Http;

using Api.Domain.Collaboration;
using Api.Domain.Todos;
using Api.Infrastructure.Persistence;
using Api.Services;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Collaboration.Watchers;

public static class WatchTodo
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPut("/api/v1/todos/{id:guid}/watch", async (
                Guid id,
                AppDbContext db,
                ITodoAccess access,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (todo is null) return Results.NotFound();
                TodoAccessResult accessResult = await access.GetAsync(todo, userId, cancellationToken);
                if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();

                bool exists = await db.TodoWatchers.AnyAsync(
                    watcher => watcher.TodoId == id && watcher.UserId == userId, cancellationToken);
                if (!exists)
                {
                    db.TodoWatchers.Add(TodoWatcher.Create(id, userId, timeProvider.GetUtcNow()));
                    await db.SaveChangesAsync(cancellationToken);
                }

                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}

public static class UnwatchTodo
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/todos/{id:guid}/watch", async (
                Guid id,
                AppDbContext db,
                ITodoAccess access,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (todo is null) return Results.NotFound();
                TodoAccessResult accessResult = await access.GetAsync(todo, userId, cancellationToken);
                if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();

                TodoWatcher? watcher = await db.TodoWatchers.FirstOrDefaultAsync(
                    row => row.TodoId == id && row.UserId == userId, cancellationToken);
                if (watcher is not null)
                {
                    db.TodoWatchers.Remove(watcher);
                    await db.SaveChangesAsync(cancellationToken);
                }

                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}
