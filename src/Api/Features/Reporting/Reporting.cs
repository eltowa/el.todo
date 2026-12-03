using System.Text;

using Api.Common.Http;

using Api.Common.Time;
using Api.Domain.Collaboration;
using Api.Domain.Organization;
using Api.Domain.Todos;
using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Workspaces;

using Microsoft.EntityFrameworkCore;

using NodaTime;

namespace Api.Features.Reporting;

public sealed record DashboardTotals(int Total, int Completed, int Pending, int Overdue);
public sealed record DashboardResponse(string Scope, DateTimeOffset AsOf, string TimeZoneId, DashboardTotals Totals, int DueToday, int CompletedThisWeek);
public sealed record TrendPoint(DateOnly Date, int Completed, int Created);
public sealed record TrendResponse(DateOnly From, DateOnly To, string Bucket, IReadOnlyList<TrendPoint> Points);
public sealed record MemberSummaryRow(Guid UserId, string DisplayName, int Assigned, int Completed, int Overdue);
public sealed record MemberSummaryResponse(Guid WorkspaceId, DateOnly? From, DateOnly? To, IReadOnlyList<MemberSummaryRow> Members);

public static class Reporting
{
    public static void MapReporting(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/dashboard", PersonalDashboardAsync).RequireAuthorization();
        app.MapGet("/api/v1/dashboard/trends", TrendsAsync).RequireAuthorization();
        app.MapGet("/api/v1/workspaces/{id:guid}/dashboard", WorkspaceDashboardAsync).RequireAuthorization();
        app.MapGet("/api/v1/workspaces/{id:guid}/reports/member-summary", MemberSummaryAsync).RequireAuthorization();
        app.MapGet("/api/v1/reports/todos.csv", ExportCsvAsync).RequireAuthorization();
    }

    private static async Task<IResult> PersonalDashboardAsync(
        AppDbContext db,
        ITodoAccess access,
        ICurrentUser current,
        IClockZoneResolver clockZones,
        TimeProvider timeProvider,
        HttpContext http,
        string scope = "personal",
        Guid? workspaceId = null,
        CancellationToken cancellationToken = default)
    {
        if (current.UserId is not Guid userId) return Results.Unauthorized();
        DateTimeOffset now = timeProvider.GetUtcNow();
        return await BuildDashboardAsync(db, access, current, clockZones, timeProvider, http, userId, scope, workspaceId, null, cancellationToken);
    }

    private static async Task<IResult> BuildDashboardAsync(
        AppDbContext db,
        ITodoAccess access,
        ICurrentUser current,
        IClockZoneResolver clockZones,
        TimeProvider timeProvider,
        HttpContext http,
        Guid userId,
        string scope,
        Guid? workspaceId,
        Guid? workspaceFilter,
        CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        IQueryable<TodoItem> query = access.VisibleTo(db.TodoItems.AsNoTracking(), userId)
            .Where(todo => todo.ArchivedAt == null);

        if (workspaceFilter is Guid ws)
        {
            query = query.Where(todo => todo.WorkspaceId == ws);
        }
        else if (scope == "personal")
        {
            query = query.Where(todo => todo.WorkspaceId == null);
        }
        else if (scope == "workspace")
        {
            if (workspaceId is not Guid requested) return Problem(http, Error.Validation("validation_failed", "workspaceId is required."));
            query = query.Where(todo => todo.WorkspaceId == requested);
        }

        DateTimeZone zone = clockZones.GetZone(current.TimeZoneId);
        ZonedDateTime localNow = Instant.FromDateTimeOffset(now).InZone(zone);
        Instant dayStart = localNow.Date.AtStartOfDayInZone(zone).ToInstant();
        Instant dayEnd = localNow.Date.PlusDays(1).AtStartOfDayInZone(zone).ToInstant();
        Instant weekStart = localNow.Date.PlusDays(-(int)localNow.Date.DayOfWeek + 1).AtStartOfDayInZone(zone).ToInstant();

        int total = await query.CountAsync(cancellationToken);
        int completed = await query.CountAsync(todo => todo.Status == TodoStatus.Completed, cancellationToken);
        int overdue = await query.CountAsync(todo => todo.Status != TodoStatus.Completed && todo.DueAt != null && todo.DueAt < now, cancellationToken);
        int dueToday = await query.CountAsync(
            todo => todo.Status != TodoStatus.Completed && todo.DueAt != null
                && todo.DueAt >= dayStart.ToDateTimeOffset() && todo.DueAt < dayEnd.ToDateTimeOffset(),
            cancellationToken);
        int completedThisWeek = await query.CountAsync(
            todo => todo.CompletedAt != null && todo.CompletedAt >= weekStart.ToDateTimeOffset(),
            cancellationToken);

        return Results.Ok(new DashboardResponse(scope, now, current.TimeZoneId,
            new DashboardTotals(total, completed, total - completed, overdue), dueToday, completedThisWeek));
    }

    private static async Task<IResult> WorkspaceDashboardAsync(
        Guid id,
        AppDbContext db,
        IWorkspaceAccess access,
        ITodoAccess todoAccess,
        ICurrentUser current,
        IClockZoneResolver clockZones,
        TimeProvider timeProvider,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        if (current.UserId is not Guid userId) return Results.Unauthorized();
        Membership? membership = await access.GetMembershipAsync(id, userId, cancellationToken);
        if (membership is null) return Results.NotFound();
        if (!access.Has(membership, WorkspacePermission.ReportsView))
            return Problem(http, Error.Forbidden("permission_denied", "You cannot view reports."));

        DateTimeOffset now = timeProvider.GetUtcNow();
        IQueryable<TodoItem> query = db.TodoItems.AsNoTracking()
            .Where(todo => todo.WorkspaceId == id && todo.ArchivedAt == null);
        int total = await query.CountAsync(cancellationToken);
        int completed = await query.CountAsync(todo => todo.Status == TodoStatus.Completed, cancellationToken);
        int overdue = await query.CountAsync(todo => todo.Status != TodoStatus.Completed && todo.DueAt != null && todo.DueAt < now, cancellationToken);
        int memberCount = await db.WorkspaceMembers.AsNoTracking().CountAsync(m => m.WorkspaceId == id, cancellationToken);
        int activeMemberCount = await db.WorkspaceMembers.AsNoTracking().CountAsync(m => m.WorkspaceId == id && m.Status == WorkspaceMemberStatus.Active, cancellationToken);

        return Results.Ok(new
        {
            workspaceId = id,
            asOf = now,
            totals = new DashboardTotals(total, completed, total - completed, overdue),
            memberCount,
            activeMemberCount
        });
    }

    private static async Task<IResult> TrendsAsync(
        AppDbContext db,
        ITodoAccess access,
        ICurrentUser current,
        IClockZoneResolver clockZones,
        TimeProvider timeProvider,
        HttpContext http,
        DateOnly? from = null,
        DateOnly? to = null,
        string bucket = "day",
        string scope = "personal",
        CancellationToken cancellationToken = default)
    {
        if (current.UserId is not Guid userId) return Results.Unauthorized();
        if (bucket is not ("day" or "week"))
            return Problem(http, Error.Validation("validation_failed", "The bucket must be day or week."));

        DateTimeOffset now = timeProvider.GetUtcNow();
        DateTimeZone zone = clockZones.GetZone(current.TimeZoneId);
        LocalDate today = Instant.FromDateTimeOffset(now).InZone(zone).Date;
        DateOnly fromDate = from ?? DateOnly.FromDateTime(today.PlusDays(-29).ToDateTimeUnspecified());
        DateOnly toDate = to ?? DateOnly.FromDateTime(today.ToDateTimeUnspecified());
        if (fromDate > toDate) return Problem(http, Error.Validation("invalid_range", "from must be before to."));
        if (toDate.DayNumber - fromDate.DayNumber > 366)
            return Problem(http, Error.Validation("range_too_large", "The range cannot exceed 366 days."));

        IQueryable<TodoItem> query = access.VisibleTo(db.TodoItems.AsNoTracking(), userId).Where(todo => todo.ArchivedAt == null);
        if (scope == "personal") query = query.Where(todo => todo.WorkspaceId == null);

        Instant rangeStart = LocalDate.FromDateOnly(fromDate).AtStartOfDayInZone(zone).ToInstant();
        Instant rangeEnd = LocalDate.FromDateOnly(toDate).PlusDays(1).AtStartOfDayInZone(zone).ToInstant();
        DateTimeOffset start = rangeStart.ToDateTimeOffset();
        DateTimeOffset end = rangeEnd.ToDateTimeOffset();

        List<DateTimeOffset> created = await query.Where(todo => todo.CreatedAt >= start && todo.CreatedAt < end)
            .Select(todo => todo.CreatedAt).ToListAsync(cancellationToken);
        List<DateTimeOffset> completed = await query.Where(todo => todo.CompletedAt != null && todo.CompletedAt >= start && todo.CompletedAt < end)
            .Select(todo => todo.CompletedAt!.Value).ToListAsync(cancellationToken);

        List<TrendPoint> points = [];
        for (LocalDate date = LocalDate.FromDateOnly(fromDate); date <= LocalDate.FromDateOnly(toDate); date = bucket == "week" ? date.PlusWeeks(1) : date.PlusDays(1))
        {
            LocalDate bucketEnd = bucket == "week" ? date.PlusWeeks(1) : date.PlusDays(1);
            Instant bucketStartInstant = date.AtStartOfDayInZone(zone).ToInstant();
            Instant bucketEndInstant = bucketEnd.AtStartOfDayInZone(zone).ToInstant();
            int createdCount = created.Count(timestamp => timestamp >= bucketStartInstant.ToDateTimeOffset() && timestamp < bucketEndInstant.ToDateTimeOffset());
            int completedCount = completed.Count(timestamp => timestamp >= bucketStartInstant.ToDateTimeOffset() && timestamp < bucketEndInstant.ToDateTimeOffset());
            points.Add(new TrendPoint(DateOnly.FromDateTime(date.ToDateTimeUnspecified()), completedCount, createdCount));
        }

        return Results.Ok(new TrendResponse(fromDate, toDate, bucket, points));
    }

    private static async Task<IResult> MemberSummaryAsync(
        Guid id,
        AppDbContext db,
        IWorkspaceAccess access,
        ICurrentUser current,
        TimeProvider timeProvider,
        HttpContext http,
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default)
    {
        if (current.UserId is not Guid userId) return Results.Unauthorized();
        Membership? membership = await access.GetMembershipAsync(id, userId, cancellationToken);
        if (membership is null) return Results.NotFound();
        if (!access.Has(membership, WorkspacePermission.ReportsMembers))
            return Problem(http, Error.Forbidden("permission_denied", "You cannot view member reports."));

        DateTimeOffset now = timeProvider.GetUtcNow();
        var members = await db.WorkspaceMembers.AsNoTracking()
            .Where(member => member.WorkspaceId == id && member.Status == WorkspaceMemberStatus.Active)
            .Join(db.Users.AsNoTracking(), member => member.UserId, user => user.Id,
                (member, user) => new { member.UserId, user.DisplayName })
            .ToListAsync(cancellationToken);

        List<MemberSummaryRow> rows = [];
        foreach (var member in members)
        {
            var assignedQuery = from assignee in db.TodoAssignees.AsNoTracking()
                                join todo in db.TodoItems.AsNoTracking() on assignee.TodoId equals todo.Id
                                where assignee.WorkspaceId == id && assignee.AssigneeUserId == member.UserId && assignee.UnassignedAt == null
                                select todo;
            int assigned = await assignedQuery.CountAsync(cancellationToken);
            int completed = await assignedQuery.CountAsync(todo => todo.Status == TodoStatus.Completed, cancellationToken);
            int overdue = await assignedQuery.CountAsync(todo => todo.Status != TodoStatus.Completed && todo.DueAt != null && todo.DueAt < now, cancellationToken);
            rows.Add(new MemberSummaryRow(member.UserId, member.DisplayName, assigned, completed, overdue));
        }

        return Results.Ok(new MemberSummaryResponse(id, from, to, rows));
    }

    private static async Task<IResult> ExportCsvAsync(
        AppDbContext db,
        ITodoAccess access,
        ICurrentUser current,
        TimeProvider timeProvider,
        HttpContext http,
        Guid? workspaceId = null,
        string? q = null,
        CancellationToken cancellationToken = default)
    {
        if (current.UserId is not Guid userId) return Results.Unauthorized();
        IQueryable<TodoItem> query = access.VisibleTo(db.TodoItems.AsNoTracking(), userId).Where(todo => todo.ArchivedAt == null);
        if (workspaceId is Guid ws) query = query.Where(todo => todo.WorkspaceId == ws);

        int total = await query.CountAsync(cancellationToken);
        if (total > 50_000)
            return Problem(http, Error.Custom(413, "export_too_large", "The export exceeds 50,000 rows."));

        List<TodoItem> todos = await query.OrderBy(todo => todo.CreatedAt).ThenBy(todo => todo.Id).ToListAsync(cancellationToken);
        var workspaceNames = await db.Workspaces.AsNoTracking().ToDictionaryAsync(w => w.Id, w => w.Name, cancellationToken);
        var categoryNames = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);

        var builder = new StringBuilder();
        builder.Append('\uFEFF');
        builder.Append("Id,Title,Description,Status,Priority,DueAt,CompletedAt,CreatedAt,Workspace,Category,Tags,Assignees\r\n");
        foreach (TodoItem todo in todos)
        {
            builder.Append(Csv(todo.Id.ToString())).Append(',');
            builder.Append(Csv(todo.Title)).Append(',');
            builder.Append(Csv(todo.Description ?? string.Empty)).Append(',');
            builder.Append(Csv(todo.Status.ToString())).Append(',');
            builder.Append(Csv(todo.Priority.ToString())).Append(',');
            builder.Append(Csv(todo.DueAt?.ToString("O") ?? string.Empty)).Append(',');
            builder.Append(Csv(todo.CompletedAt?.ToString("O") ?? string.Empty)).Append(',');
            builder.Append(Csv(todo.CreatedAt.ToString("O"))).Append(',');
            builder.Append(Csv(todo.WorkspaceId is Guid wid && workspaceNames.TryGetValue(wid, out string? name) ? name : string.Empty)).Append(',');
            builder.Append(Csv(todo.CategoryId is Guid cid && categoryNames.TryGetValue(cid, out string? category) ? category : string.Empty)).Append(',');
            builder.Append(Csv(string.Empty)).Append(',');
            builder.Append(Csv(string.Empty)).Append("\r\n");
        }

        return Results.Text(builder.ToString(), "text/csv; charset=utf-8");
    }

    private static string Csv(string value)
    {
        string safe = value.Length > 0 && "=+-@\t\r".Contains(value[0]) ? "'" + value : value;
        if (safe.Contains(',') || safe.Contains('"') || safe.Contains('\n') || safe.Contains('\r'))
            safe = "\"" + safe.Replace("\"", "\"\"") + "\"";
        return safe;
    }

    private static IResult Problem(HttpContext http, Error error) =>
        Results.Json(error.ToProblemDetails(http), statusCode: error.ToStatusCode());
}
