using Api.Common.Http;

using Api.Domain.Collaboration;
using Api.Domain.Todos;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Collaboration;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Todos.Subtasks;

public sealed record SubtaskResponse(Guid Id, Guid TodoId, string Title, bool IsCompleted, DateTimeOffset? CompletedAt, int SortOrder, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public static class Subtasks
{
    public static void MapSubtasks(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/todos/{id:guid}/subtasks", CreateAsync).RequireAuthorization();
        app.MapGet("/api/v1/todos/{id:guid}/subtasks", ListAsync).RequireAuthorization();
        app.MapPatch("/api/v1/todos/{id:guid}/subtasks/{sid:guid}", UpdateAsync).RequireAuthorization();
        app.MapDelete("/api/v1/todos/{id:guid}/subtasks/{sid:guid}", DeleteAsync).RequireAuthorization();
        app.MapPut("/api/v1/todos/{id:guid}/subtasks/order", ReorderAsync).RequireAuthorization();
    }

    private static async Task<IResult> CreateAsync(
        Guid id,
        CreateRequest request,
        AppDbContext db,
        ITodoAccess access,
        ICurrentUser current,
        IActivityWriter activity,
        IAntiforgery antiforgery,
        HttpContext http,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
        if (csrf is not null) return csrf;
        if (current.UserId is not Guid userId) return Results.Unauthorized();

        TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (todo is null) return Results.NotFound();
        TodoAccessResult accessResult = await access.GetAsync(todo, userId, cancellationToken);
        if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();
        if (todo.ArchivedAt is not null)
            return Results.Json(Error.Conflict("todo_archived", "The todo is archived.").ToProblemDetails(http), statusCode: 409);
        if (accessResult.Edit != AccessDecision.Allowed)
            return Results.Json(Error.Forbidden("permission_denied", "You cannot edit this todo.").ToProblemDetails(http), statusCode: 403);

        int count = await db.Subtasks.AsNoTracking().CountAsync(subtask => subtask.TodoId == id, cancellationToken);
        if (count >= 100)
            return Results.Json(Error.Conflict("too_many_subtasks", "The todo already has the maximum number of subtasks.").ToProblemDetails(http), statusCode: 409);

        int maxOrder = await db.Subtasks.AsNoTracking().Where(subtask => subtask.TodoId == id)
            .Select(subtask => (int?)subtask.SortOrder).MaxAsync(cancellationToken) ?? 0;
        DateTimeOffset now = timeProvider.GetUtcNow();
        ErrorOr<Subtask> created = Subtask.Create(id, request.Title, maxOrder + 1024, now);
        if (created.IsError)
            return Results.Json(created.Errors.ToProblemDetails(http), statusCode: created.FirstError.ToStatusCode());

        Subtask subtask = created.Value;
        db.Subtasks.Add(subtask);
        activity.Add(id, todo.WorkspaceId, userId, ActivityType.SubtaskAdded);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Created($"/api/v1/todos/{id}/subtasks/{subtask.Id}", Respond(subtask));
    }

    private static async Task<IResult> ListAsync(
        Guid id,
        AppDbContext db,
        ITodoAccess access,
        ICurrentUser current,
        HttpContext http)
    {
        if (current.UserId is not Guid userId) return Results.Unauthorized();
        TodoItem? todo = await db.TodoItems.AsNoTracking().FirstOrDefaultAsync(row => row.Id == id, http.RequestAborted);
        if (todo is null) return Results.NotFound();
        TodoAccessResult accessResult = await access.GetAsync(todo, userId, http.RequestAborted);
        if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();

        List<SubtaskResponse> items = await db.Subtasks.AsNoTracking()
            .Where(subtask => subtask.TodoId == id)
            .OrderBy(subtask => subtask.SortOrder).ThenBy(subtask => subtask.Id)
            .Select(subtask => Respond(subtask))
            .ToListAsync(http.RequestAborted);
        return Results.Ok(items);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        Guid sid,
        UpdateRequest request,
        AppDbContext db,
        ITodoAccess access,
        ICurrentUser current,
        IActivityWriter activity,
        IAntiforgery antiforgery,
        HttpContext http,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
        if (csrf is not null) return csrf;
        if (current.UserId is not Guid userId) return Results.Unauthorized();

        TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (todo is null) return Results.NotFound();
        TodoAccessResult accessResult = await access.GetAsync(todo, userId, cancellationToken);
        if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();
        if (todo.ArchivedAt is not null)
            return Results.Json(Error.Conflict("todo_archived", "The todo is archived.").ToProblemDetails(http), statusCode: 409);
        if (accessResult.Edit != AccessDecision.Allowed)
            return Results.Json(Error.Forbidden("permission_denied", "You cannot edit this todo.").ToProblemDetails(http), statusCode: 403);

        Subtask? subtask = await db.Subtasks.FirstOrDefaultAsync(row => row.Id == sid && row.TodoId == id, cancellationToken);
        if (subtask is null) return Results.NotFound();

        DateTimeOffset now = timeProvider.GetUtcNow();
        bool changed = false;
        if (request.Title is not null)
        {
            try { changed |= subtask.UpdateTitle(request.Title, now); }
            catch (InvalidOperationException exception)
            {
                return Results.Json(Error.Validation("validation_failed", exception.Message).ToProblemDetails(http), statusCode: 400);
            }
        }

        if (request.IsCompleted is bool isCompleted)
        {
            if (isCompleted)
            {
                if (subtask.Complete(now)) { changed = true; activity.Add(id, todo.WorkspaceId, userId, ActivityType.SubtaskCompleted); }
            }
            else if (subtask.Reopen(now))
            {
                changed = true;
                activity.Add(id, todo.WorkspaceId, userId, ActivityType.SubtaskUpdated);
            }
        }

        if (changed)
        {
            if (request.IsCompleted is null) activity.Add(id, todo.WorkspaceId, userId, ActivityType.SubtaskUpdated);
            await db.SaveChangesAsync(cancellationToken);
        }

        return Results.Ok(Respond(subtask));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        Guid sid,
        AppDbContext db,
        ITodoAccess access,
        ICurrentUser current,
        IActivityWriter activity,
        IAntiforgery antiforgery,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
        if (csrf is not null) return csrf;
        if (current.UserId is not Guid userId) return Results.Unauthorized();

        TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (todo is null) return Results.NotFound();
        TodoAccessResult accessResult = await access.GetAsync(todo, userId, cancellationToken);
        if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();
        if (accessResult.Edit != AccessDecision.Allowed)
            return Results.Json(Error.Forbidden("permission_denied", "You cannot edit this todo.").ToProblemDetails(http), statusCode: 403);

        Subtask? subtask = await db.Subtasks.FirstOrDefaultAsync(row => row.Id == sid && row.TodoId == id, cancellationToken);
        if (subtask is null) return Results.NoContent();

        db.Subtasks.Remove(subtask);
        activity.Add(id, todo.WorkspaceId, userId, ActivityType.SubtaskDeleted);
        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ReorderAsync(
        Guid id,
        ReorderRequest request,
        AppDbContext db,
        ITodoAccess access,
        ICurrentUser current,
        IActivityWriter activity,
        IAntiforgery antiforgery,
        HttpContext http,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
        if (csrf is not null) return csrf;
        if (current.UserId is not Guid userId) return Results.Unauthorized();

        TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (todo is null) return Results.NotFound();
        TodoAccessResult accessResult = await access.GetAsync(todo, userId, cancellationToken);
        if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();
        if (accessResult.Edit != AccessDecision.Allowed)
            return Results.Json(Error.Forbidden("permission_denied", "You cannot edit this todo.").ToProblemDetails(http), statusCode: 403);

        List<Subtask> subtasks = await db.Subtasks.Where(row => row.TodoId == id).ToListAsync(cancellationToken);
        Guid[] ids = (request.Ids ?? []).Distinct().ToArray();
        if (ids.Length != subtasks.Count || !ids.ToHashSet().SetEquals(subtasks.Select(subtask => subtask.Id)))
            return Results.Json(Error.Validation("ids_mismatch", "The id set must match the todo's subtasks.").ToProblemDetails(http), statusCode: 400);

        DateTimeOffset now = timeProvider.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        for (int position = 0; position < ids.Length; position++)
        {
            Subtask subtask = subtasks.Single(row => row.Id == ids[position]);
            subtask.SetSortOrder(1024 * (position + 1), now);
        }

        activity.Add(id, todo.WorkspaceId, userId, ActivityType.SubtaskReordered);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    private static SubtaskResponse Respond(Subtask subtask) =>
        new(subtask.Id, subtask.TodoId, subtask.Title, subtask.IsCompleted, subtask.CompletedAt, subtask.SortOrder, subtask.CreatedAt, subtask.UpdatedAt);

    public sealed record CreateRequest(string Title);
    public sealed record UpdateRequest(string? Title, bool? IsCompleted);
    public sealed record ReorderRequest(Guid[]? Ids);
}
