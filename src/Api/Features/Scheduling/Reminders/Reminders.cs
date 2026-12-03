using Api.Common.Http;
using Api.Common.Paging;

using Api.Domain.Scheduling;
using Api.Domain.Todos;
using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Workspaces;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Scheduling.Reminders;

public sealed record ReminderResponse(
    Guid Id,
    Guid RecipientUserId,
    string Kind,
    int? OffsetMinutes,
    DateTimeOffset RemindAt,
    string Status);

public static class Reminders
{
    public static void MapReminders(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/todos/{id:guid}/reminders", CreateAsync).RequireAuthorization();
        app.MapGet("/api/v1/todos/{id:guid}/reminders", ListAsync).RequireAuthorization();
        app.MapPatch("/api/v1/todos/{id:guid}/reminders/{rid:guid}", UpdateAsync).RequireAuthorization();
        app.MapDelete("/api/v1/todos/{id:guid}/reminders/{rid:guid}", DeleteAsync).RequireAuthorization();
    }

    private static async Task<IResult> CreateAsync(
        Guid id,
        CreateRequest request,
        AppDbContext db,
        ITodoAccess access,
        IWorkspaceAccess workspaceAccess,
        ICurrentUser current,
        IAuditWriter audit,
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
            return Problem(http, Error.Conflict("todo_archived", "The todo is archived."));

        Guid recipient = request.RecipientUserId ?? userId;
        if (recipient != userId)
        {
            bool canAssign = accessResult.Membership is not null
                && RolePermissions.Has(accessResult.Membership.Role, WorkspacePermission.TodoAssign);
            bool assigned = await db.TodoAssignees.AsNoTracking().AnyAsync(
                a => a.TodoId == id && a.AssigneeUserId == recipient && a.UnassignedAt == null, cancellationToken);
            if (!canAssign || !assigned)
                return Problem(http, Error.Forbidden("permission_denied", "You cannot set a reminder for that user."));
        }

        int active = await db.Reminders.AsNoTracking().CountAsync(
            reminder => reminder.TodoId == id && reminder.RecipientUserId == recipient
                && (reminder.Status == ReminderStatus.Scheduled || reminder.Status == ReminderStatus.Processing),
            cancellationToken);
        if (active >= 10)
            return Problem(http, Error.Conflict("too_many_reminders", "Too many reminders for this recipient."));

        DateTimeOffset now = timeProvider.GetUtcNow();
        ErrorOr<Reminder> created;
        if (request.Kind.Equals("Absolute", StringComparison.OrdinalIgnoreCase))
        {
            if (request.RemindAt is not DateTimeOffset remindAt)
                return Problem(http, Error.Validation("invalid_reminder", "remindAt is required."));
            created = Reminder.CreateAbsolute(id, todo.WorkspaceId, recipient, userId, remindAt, now);
        }
        else if (request.Kind.Equals("BeforeDue", StringComparison.OrdinalIgnoreCase))
        {
            if (todo.DueAt is not DateTimeOffset dueAt || request.OffsetMinutes is not int offset)
                return Problem(http, Error.Validation("invalid_reminder", "A due date and offset are required."));
            created = Reminder.CreateBeforeDue(id, todo.WorkspaceId, recipient, userId, dueAt, offset, now);
        }
        else
        {
            return Problem(http, Error.Validation("invalid_reminder", "The reminder kind is invalid."));
        }

        if (created.IsError)
            return Problem(http, created.FirstError);

        Reminder reminder = created.Value;
        bool duplicate = await db.Reminders.AsNoTracking().AnyAsync(
            row => row.TodoId == id && row.RecipientUserId == recipient && row.Kind == reminder.Kind && row.RemindAtUtc == reminder.RemindAtUtc,
            cancellationToken);
        if (duplicate)
            return Problem(http, Error.Conflict("reminder_exists", "An identical reminder already exists."));

        db.Reminders.Add(reminder);
        if (todo.WorkspaceId is Guid ws)
            audit.Workspace(ws, WorkspaceAuditType.OrganizationChanged, userId, null, new { entity = "reminder", action = "created" });
        await db.SaveChangesAsync(cancellationToken);
        return Results.Created($"/api/v1/todos/{id}/reminders/{reminder.Id}", Respond(reminder));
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

        List<ReminderResponse> items = await db.Reminders.AsNoTracking()
            .Where(reminder => reminder.TodoId == id)
            .OrderBy(reminder => reminder.RemindAtUtc)
            .Select(reminder => new ReminderResponse(reminder.Id, reminder.RecipientUserId, reminder.Kind.ToString(), reminder.OffsetMinutes, reminder.RemindAtUtc, reminder.Status.ToString()))
            .ToListAsync(http.RequestAborted);
        return Results.Ok(items);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        Guid rid,
        UpdateRequest request,
        AppDbContext db,
        ITodoAccess access,
        ICurrentUser current,
        IAuditWriter audit,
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

        Reminder? reminder = await db.Reminders.FirstOrDefaultAsync(row => row.Id == rid && row.TodoId == id, cancellationToken);
        if (reminder is null) return Results.NotFound();
        bool canEdit = reminder.CreatedByUserId == userId || accessResult.Edit == AccessDecision.Allowed;
        if (!canEdit) return Problem(http, Error.Forbidden("permission_denied", "You cannot edit this reminder."));
        if (reminder.Status != ReminderStatus.Scheduled)
            return Problem(http, Error.Conflict("reminder_not_scheduled", "The reminder is not scheduled."));

        DateTimeOffset now = timeProvider.GetUtcNow();
        if (reminder.Kind == ReminderKind.Absolute && request.RemindAt is DateTimeOffset remindAt)
        {
            if (remindAt <= now) return Problem(http, Error.Validation("reminder_in_past", "The reminder time must be in the future."));
            reminder.Reschedule(remindAt, now);
        }
        else if (reminder.Kind == ReminderKind.BeforeDue && request.OffsetMinutes is int offset && todo.DueAt is DateTimeOffset dueAt)
        {
            ErrorOr<Reminder> replacement = Reminder.CreateBeforeDue(id, todo.WorkspaceId, reminder.RecipientUserId, reminder.CreatedByUserId, dueAt, offset, now);
            if (replacement.IsError) return Problem(http, replacement.FirstError);
            reminder.Reschedule(replacement.Value.RemindAtUtc, now);
            reminder.SetOffset(offset);
        }

        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(Respond(reminder));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        Guid rid,
        AppDbContext db,
        ITodoAccess access,
        ICurrentUser current,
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

        Reminder? reminder = await db.Reminders.FirstOrDefaultAsync(row => row.Id == rid && row.TodoId == id, cancellationToken);
        if (reminder is null) return Results.NoContent();
        bool canEdit = reminder.CreatedByUserId == userId || accessResult.Edit == AccessDecision.Allowed;
        if (!canEdit) return Problem(http, Error.Forbidden("permission_denied", "You cannot delete this reminder."));

        reminder.Cancel(timeProvider.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static ReminderResponse Respond(Reminder reminder) =>
        new(reminder.Id, reminder.RecipientUserId, reminder.Kind.ToString(), reminder.OffsetMinutes, reminder.RemindAtUtc, reminder.Status.ToString());

    private static IResult Problem(HttpContext http, Error error) =>
        Results.Json(error.ToProblemDetails(http), statusCode: error.ToStatusCode());

    public sealed record CreateRequest(string Kind, DateTimeOffset? RemindAt, int? OffsetMinutes, Guid? RecipientUserId);
    public sealed record UpdateRequest(DateTimeOffset? RemindAt, int? OffsetMinutes);
}
