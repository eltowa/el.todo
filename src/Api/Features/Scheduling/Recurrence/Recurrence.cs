using Api.Common.Http;

using Api.Common.Time;
using Api.Domain.Scheduling;
using Api.Domain.Todos;
using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Scheduling;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Scheduling.Recurrence;

public sealed record RecurrenceResponse(
    Guid Id,
    string Frequency,
    int Interval,
    short[]? ByWeekdays,
    short? ByMonthDay,
    DateTime StartLocal,
    string TimeZoneId,
    DateOnly? EndsOn,
    int? MaxOccurrences,
    string GenerationPolicy,
    string Status,
    DateTimeOffset? NextOccurrenceAt,
    int OccurrencesGenerated,
    uint Version);

public static class Recurrence
{
    public static void MapRecurrence(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/todos/{id:guid}/recurrence", CreateAsync).RequireAuthorization();
        app.MapGet("/api/v1/todos/{id:guid}/recurrence", GetAsync).RequireAuthorization();
        app.MapPatch("/api/v1/todos/{id:guid}/recurrence", UpdateAsync).RequireAuthorization();
        app.MapPost("/api/v1/todos/{id:guid}/recurrence/stop", StopAsync).RequireAuthorization();
    }

    private static async Task<IResult> CreateAsync(
        Guid id,
        CreateRequest request,
        AppDbContext db,
        ITodoAccess access,
        ICurrentUser current,
        IRecurrenceCalculator calculator,
        IClockZoneResolver clockZones,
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
        if (accessResult.Edit != AccessDecision.Allowed)
            return Problem(http, Error.Forbidden("permission_denied", "You cannot edit this todo."));

        bool exists = await db.RecurrenceRules.AnyAsync(
            rule => rule.TemplateTodoId == id && rule.Status != RecurrenceRuleStatus.Ended, cancellationToken);
        if (exists)
            return Problem(http, Error.Conflict("recurrence_exists", "A recurrence rule already exists."));

        if (!clockZones.IsValid(request.TimeZoneId))
            return Problem(http, Error.Validation("invalid_time_zone", "The time zone is not known."));
        if (!Enum.TryParse<RecurrenceFrequency>(request.Frequency, true, out RecurrenceFrequency frequency))
            return Problem(http, Error.Validation("invalid_recurrence", "The frequency is invalid."));
        if (!Enum.TryParse<GenerationPolicy>(request.GenerationPolicy, true, out GenerationPolicy policy))
            return Problem(http, Error.Validation("invalid_recurrence", "The generation policy is invalid."));

        DateTimeOffset now = timeProvider.GetUtcNow();
        ErrorOr<RecurrenceRule> created = RecurrenceRule.Create(
            todo.Id, todo.WorkspaceId, todo.OwnerUserId, frequency, request.Interval, request.ByWeekdays, request.ByMonthDay,
            request.StartLocal, request.TimeZoneId, request.EndsOn, request.MaxOccurrences, policy, now);
        if (created.IsError)
            return Problem(http, Error.Validation(created.FirstError.Code, created.FirstError.Description));

        RecurrenceRule rule = created.Value;
        DateTimeOffset? next = calculator.NextAfter(rule, now, out _);
        rule.ScheduleNext(next);
        db.RecurrenceRules.Add(rule);
        if (todo.WorkspaceId is Guid ws)
            audit.Workspace(ws, WorkspaceAuditType.OrganizationChanged, userId, null, new { entity = "recurrence", action = "created" });
        await db.SaveChangesAsync(cancellationToken);
        return Results.Created($"/api/v1/todos/{id}/recurrence", Respond(rule));
    }

    private static async Task<IResult> GetAsync(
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

        RecurrenceRule? rule = await db.RecurrenceRules.AsNoTracking()
            .FirstOrDefaultAsync(row => row.TemplateTodoId == id && row.Status != RecurrenceRuleStatus.Ended, http.RequestAborted);
        if (rule is null) return Problem(http, Error.NotFound("recurrence_not_found", "No recurrence rule exists."));
        return Results.Ok(Respond(rule));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateRequest request,
        AppDbContext db,
        ITodoAccess access,
        ICurrentUser current,
        IRecurrenceCalculator calculator,
        IClockZoneResolver clockZones,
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
        if (accessResult.Edit != AccessDecision.Allowed)
            return Problem(http, Error.Forbidden("permission_denied", "You cannot edit this todo."));

        RecurrenceRule? rule = await db.RecurrenceRules.FirstOrDefaultAsync(
            row => row.TemplateTodoId == id && row.Status != RecurrenceRuleStatus.Ended, cancellationToken);
        if (rule is null) return Problem(http, Error.NotFound("recurrence_not_found", "No recurrence rule exists."));

        if (!TryParseEtag(http, out uint version) || rule.Version != version)
            return Problem(http, Error.Conflict("concurrency_conflict", "The recurrence rule has changed."));

        if (request.Status is not null && request.Status.Equals("Active", StringComparison.OrdinalIgnoreCase))
            rule.Resume(timeProvider.GetUtcNow());
        if (request.TimeZoneId is not null)
        {
            if (!clockZones.IsValid(request.TimeZoneId))
                return Problem(http, Error.Validation("invalid_time_zone", "The time zone is not known."));
        }

        DateTimeOffset? next = calculator.NextAfter(rule, timeProvider.GetUtcNow(), out _);
        rule.ScheduleNext(next);
        if (todo.WorkspaceId is Guid ws)
            audit.Workspace(ws, WorkspaceAuditType.OrganizationChanged, userId, null, new { entity = "recurrence", action = "updated" });
        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(Respond(rule));
    }

    private static async Task<IResult> StopAsync(
        Guid id,
        StopRequest request,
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
        if (accessResult.Edit != AccessDecision.Allowed)
            return Problem(http, Error.Forbidden("permission_denied", "You cannot edit this todo."));

        RecurrenceRule? rule = await db.RecurrenceRules.FirstOrDefaultAsync(
            row => row.TemplateTodoId == id && row.Status != RecurrenceRuleStatus.Ended, cancellationToken);
        if (rule is null) return Results.NoContent();

        DateTimeOffset now = timeProvider.GetUtcNow();
        bool changed = request.Mode.Equals("End", StringComparison.OrdinalIgnoreCase) ? rule.End(now) : rule.Pause(now);
        if (changed)
        {
            if (todo.WorkspaceId is Guid ws)
                audit.Workspace(ws, WorkspaceAuditType.OrganizationChanged, userId, null, new { entity = "recurrence", action = "stopped" });
            await db.SaveChangesAsync(cancellationToken);
        }

        return Results.NoContent();
    }

    private static RecurrenceResponse Respond(RecurrenceRule rule) =>
        new(rule.Id, rule.Frequency.ToString(), rule.IntervalCount, rule.ByWeekdays, rule.ByMonthDay, rule.StartLocal,
            rule.TimeZoneId, rule.EndsOnLocal, rule.MaxOccurrences, rule.GenerationPolicy.ToString(), rule.Status.ToString(),
            rule.NextOccurrenceUtc, rule.OccurrencesGenerated, rule.Version);

    private static IResult Problem(HttpContext http, Error error) =>
        Results.Json(error.ToProblemDetails(http), statusCode: error.ToStatusCode());

    private static bool TryParseEtag(HttpContext http, out uint version)
    {
        version = 0;
        if (!http.Request.Headers.TryGetValue("If-Match", out var ifMatch) || string.IsNullOrWhiteSpace(ifMatch.ToString())) return false;
        string value = ifMatch.ToString().Trim();
        if (!value.StartsWith("W/\"", StringComparison.Ordinal) || !value.EndsWith('"')) return false;
        return uint.TryParse(value[3..^1], out version);
    }

    public sealed record CreateRequest(
        string Frequency,
        int Interval,
        short[]? ByWeekdays,
        short? ByMonthDay,
        DateTime StartLocal,
        string TimeZoneId,
        DateOnly? EndsOn,
        int? MaxOccurrences,
        string GenerationPolicy);

    public sealed record UpdateRequest(string? Status, string? TimeZoneId);
    public sealed record StopRequest(string Mode);
}
