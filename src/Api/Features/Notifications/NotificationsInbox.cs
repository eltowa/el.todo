using Api.Common.Http;
using Api.Common.Paging;

using Api.Domain.Notifications;
using Api.Infrastructure.Persistence;
using Api.Services;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Notifications;

public sealed record NotificationResponse(
    Guid Id,
    string Category,
    string Title,
    string Body,
    string? LinkPath,
    bool IsRead,
    DateTimeOffset? ReadAt,
    DateTimeOffset CreatedAt);

public static class GetNotifications
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/notifications", async (
                AppDbContext db,
                ICurrentUser current,
                HttpContext http,
                bool unreadOnly = false,
                int page = 1,
                int pageSize = 25) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                IQueryable<Notification> query = db.Notifications.AsNoTracking()
                    .Where(notification => notification.RecipientUserId == userId);
                if (unreadOnly) query = query.Where(notification => !notification.IsRead);

                IQueryable<NotificationResponse> projected = query
                    .OrderByDescending(notification => notification.CreatedAt).ThenBy(notification => notification.Id)
                    .Select(notification => new NotificationResponse(
                        notification.Id, notification.Category.ToString(), notification.Title, notification.Body,
                        notification.LinkPath, notification.IsRead, notification.ReadAt, notification.CreatedAt));

                int total = await projected.CountAsync(http.RequestAborted);
                List<NotificationResponse> items = await projected.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(http.RequestAborted);
                return Results.Ok(new PagedResponse<NotificationResponse>(items, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize)));
            }).RequireAuthorization();
        }
    }
}

public static class GetUnreadCount
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/notifications/unread-count", async (
                AppDbContext db,
                ICurrentUser current,
                HttpContext http) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                int count = await db.Notifications.AsNoTracking()
                    .CountAsync(notification => notification.RecipientUserId == userId && !notification.IsRead, http.RequestAborted);
                return Results.Ok(new { count });
            }).RequireAuthorization();
        }
    }
}

public static class MarkAsRead
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/notifications/{id:guid}/read", async (
                Guid id,
                AppDbContext db,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                Notification? notification = await db.Notifications
                    .FirstOrDefaultAsync(row => row.Id == id && row.RecipientUserId == userId, cancellationToken);
                if (notification is null) return Results.NotFound();
                if (!notification.IsRead)
                {
                    notification.MarkRead(timeProvider.GetUtcNow());
                    await db.SaveChangesAsync(cancellationToken);
                }

                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}

public static class MarkAllAsRead
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/notifications/read-all", async (
                AppDbContext db,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                DateTimeOffset now = timeProvider.GetUtcNow();
                await db.Notifications
                    .Where(notification => notification.RecipientUserId == userId && !notification.IsRead)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(notification => notification.IsRead, true)
                        .SetProperty(notification => notification.ReadAt, now), cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}

public sealed record PreferenceResponse(string Category, bool InAppEnabled, bool EmailEnabled, bool Mandatory);

public static class GetNotificationPreferences
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/notifications/preferences", async (
                AppDbContext db,
                ICurrentUser current,
                HttpContext http) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                List<NotificationPreference> stored = await db.NotificationPreferences.AsNoTracking()
                    .Where(preference => preference.UserId == userId).ToListAsync(http.RequestAborted);
                Dictionary<NotificationCategory, NotificationPreference> map = stored.ToDictionary(p => p.Category);
                List<PreferenceResponse> result = Enum.GetValues<NotificationCategory>()
                    .Select(category =>
                    {
                        bool mandatory = NotificationCategoryRules.IsMandatory(category);
                        map.TryGetValue(category, out NotificationPreference? preference);
                        return new PreferenceResponse(
                            category.ToString(),
                            mandatory || (preference?.InAppEnabled ?? true),
                            mandatory || (preference?.EmailEnabled ?? true),
                            mandatory);
                    })
                    .ToList();
                return Results.Ok(result);
            }).RequireAuthorization();
        }
    }
}

public static class UpdateNotificationPreferences
{
    public sealed record Item(string Category, bool InAppEnabled, bool EmailEnabled);
    public sealed record Request(Item[]? Preferences);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPut("/api/v1/notifications/preferences", async (
                Request request,
                AppDbContext db,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                Item[] items = request.Preferences ?? [];
                foreach (Item item in items)
                {
                    if (!Enum.TryParse<NotificationCategory>(item.Category, true, out NotificationCategory category) || !Enum.IsDefined(category))
                        return Results.Json(Error.Validation("unknown_category", "The category is not known.").ToProblemDetails(http), statusCode: 400);
                    if (NotificationCategoryRules.IsMandatory(category) && (!item.InAppEnabled || !item.EmailEnabled))
                        return Results.Json(Error.Validation("mandatory_notification", "Mandatory notifications cannot be disabled.").ToProblemDetails(http), statusCode: 400);
                }

                DateTimeOffset now = timeProvider.GetUtcNow();
                foreach (Item item in items)
                {
                    NotificationCategory category = Enum.Parse<NotificationCategory>(item.Category, true);
                    NotificationPreference? preference = await db.NotificationPreferences
                        .FirstOrDefaultAsync(row => row.UserId == userId && row.Category == category, cancellationToken);
                    if (preference is null)
                    {
                        var created = NotificationPreference.Create(userId, category, item.InAppEnabled, item.EmailEnabled, now);
                        if (!created.IsError) db.NotificationPreferences.Add(created.Value);
                    }
                    else
                    {
                        preference.Update(item.InAppEnabled, item.EmailEnabled, now);
                    }
                }

                await db.SaveChangesAsync(cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}
