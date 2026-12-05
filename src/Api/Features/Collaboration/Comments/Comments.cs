using Api.Common.Http;
using Api.Common.Paging;

using Api.Domain.Collaboration;
using Api.Domain.Notifications;
using Api.Domain.Todos;
using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Collaboration;
using Api.Services.Notifications;
using Api.Services.Workspaces;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Collaboration.Comments;

public sealed record CommentAuthor(Guid Id, string DisplayName);

public sealed record CommentResponse(
    Guid Id,
    Guid TodoId,
    CommentAuthor Author,
    string Body,
    IReadOnlyList<Guid> Mentions,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EditedAt);

public static class AddComment
{
    public sealed record Request(string Body, Guid[]? MentionedUserIds);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/todos/{id:guid}/comments", async (
                Guid id,
                Request request,
                AppDbContext db,
                ITodoAccess access,
                IWorkspaceAccess workspaceAccess,
                ICurrentUser current,
                IActivityWriter activity,
                INotificationWriter notify,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid actorId) return Results.Unauthorized();

                TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (todo is null) return Results.NotFound();
                TodoAccessResult accessResult = await access.GetAsync(todo, actorId, cancellationToken);
                if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();
                if (todo.WorkspaceId is null)
                    return Results.Json(Error.Validation("personal_todo_not_commentable", "Personal todos cannot be commented on.").ToProblemDetails(http), statusCode: 400);
                Membership? membership = accessResult.Membership;
                if (membership is null || !workspaceAccess.Has(membership, WorkspacePermission.CommentCreate))
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot comment on this todo.").ToProblemDetails(http), statusCode: 403);
                if (todo.ArchivedAt is not null)
                    return Results.Json(Error.Conflict("todo_archived", "The todo is archived.").ToProblemDetails(http), statusCode: 409);

                Guid[] mentions = (request.MentionedUserIds ?? []).Distinct().ToArray();
                ErrorOr<bool> mentionValidation = await ValidateMentionsAsync(db, todo, actorId, mentions, cancellationToken);
                if (mentionValidation.IsError)
                    return Results.Json(mentionValidation.Errors.ToProblemDetails(http), statusCode: mentionValidation.FirstError.ToStatusCode());

                DateTimeOffset now = timeProvider.GetUtcNow();
                ErrorOr<TodoComment> created = TodoComment.Create(id, todo.WorkspaceId.Value, actorId, request.Body, mentions, now);
                if (created.IsError)
                    return Results.Json(created.Errors.ToProblemDetails(http), statusCode: created.FirstError.ToStatusCode());
                TodoComment comment = created.Value;
                db.TodoComments.Add(comment);
                activity.Add(id, todo.WorkspaceId, actorId, ActivityType.CommentAdded);

                await NotifyRecipientsAsync(db, notify, todo, comment, actorId, mentions, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);

                return Results.Created($"/api/v1/todos/{id}/comments/{comment.Id}",
                    new CommentResponse(comment.Id, id, new CommentAuthor(actorId, current.Email ?? "You"), comment.Body, comment.MentionedUserIds, comment.CreatedAt, comment.EditedAt));
            }).RequireAuthorization();
        }
    }

    internal static async Task<ErrorOr<bool>> ValidateMentionsAsync(
        AppDbContext db,
        TodoItem todo,
        Guid actorId,
        Guid[] mentions,
        CancellationToken cancellationToken)
    {
        if (mentions.Length == 0) return true;
        if (mentions.Length > 20) return Error.Validation("invalid_mention", "At most 20 mentions are allowed.");

        Guid workspaceId = todo.WorkspaceId!.Value;
        foreach (Guid mention in mentions)
        {
            bool isMember = await db.WorkspaceMembers.AsNoTracking().AnyAsync(
                member => member.WorkspaceId == workspaceId && member.UserId == mention && member.Status == WorkspaceMemberStatus.Active,
                cancellationToken);
            if (!isMember)
                return Error.Validation("invalid_mention", "A mentioned user is not an active member.");

            WorkspaceRole role = await db.WorkspaceMembers.AsNoTracking()
                .Where(member => member.WorkspaceId == workspaceId && member.UserId == mention && member.Status == WorkspaceMemberStatus.Active)
                .Select(member => member.Role).FirstAsync(cancellationToken);
            if (role == WorkspaceRole.Guest)
            {
                bool assigned = await db.TodoAssignees.AsNoTracking().AnyAsync(
                    assignee => assignee.TodoId == todo.Id && assignee.AssigneeUserId == mention && assignee.UnassignedAt == null,
                    cancellationToken);
                if (!assigned)
                    return Error.Validation("invalid_mention", "A mentioned guest is not assigned to the todo.");
            }
        }

        return true;
    }

    internal static async Task NotifyRecipientsAsync(
        AppDbContext db,
        INotificationWriter notify,
        TodoItem todo,
        TodoComment comment,
        Guid actorId,
        Guid[] mentions,
        CancellationToken cancellationToken)
    {
        List<Guid> assignees = await db.TodoAssignees.AsNoTracking()
            .Where(assignee => assignee.TodoId == todo.Id && assignee.UnassignedAt == null)
            .Select(assignee => assignee.AssigneeUserId)
            .ToListAsync(cancellationToken);
        List<Guid> watchers = await db.TodoWatchers.AsNoTracking()
            .Where(watcher => watcher.TodoId == todo.Id)
            .Select(watcher => watcher.UserId)
            .ToListAsync(cancellationToken);

        HashSet<Guid> recipients = new(assignees);
        recipients.UnionWith(watchers);
        recipients.UnionWith(mentions);
        recipients.Remove(actorId);

        foreach (Guid recipient in recipients)
        {
            bool isMention = mentions.Contains(recipient);
            await notify.NotifyAsync(new NotificationDraft(
                recipient,
                isMention ? NotificationCategory.Mention : NotificationCategory.CommentAdded,
                isMention ? "Mentioned in {title}" : "New comment on {title}",
                new Dictionary<string, string> { ["title"] = todo.Title },
                $"/todos/{todo.Id}",
                $"comment:{comment.Id}"), cancellationToken);
        }
    }
}

public static class GetComments
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/todos/{id:guid}/comments", async (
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

                IQueryable<CommentResponse> projected =
                    from comment in db.TodoComments.AsNoTracking()
                    join author in db.Users.AsNoTracking() on comment.AuthorUserId equals author.Id
                    where comment.TodoId == id && comment.DeletedAt == null
                    orderby comment.CreatedAt, comment.Id
                    select new CommentResponse(comment.Id, comment.TodoId, new CommentAuthor(author.Id, author.DisplayName), comment.Body, comment.MentionedUserIds, comment.CreatedAt, comment.EditedAt);

                int total = await projected.CountAsync(http.RequestAborted);
                List<CommentResponse> items = await projected.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(http.RequestAborted);
                int totalPages = (int)Math.Ceiling(total / (double)pageSize);
                return Results.Ok(new PagedResponse<CommentResponse>(items, page, pageSize, total, totalPages));
            }).RequireAuthorization();
        }
    }
}

public static class UpdateComment
{
    public sealed record Request(string Body, Guid[]? MentionedUserIds);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPatch("/api/v1/todos/{id:guid}/comments/{cid:guid}", async (
                Guid id,
                Guid cid,
                Request request,
                AppDbContext db,
                ITodoAccess access,
                IWorkspaceAccess workspaceAccess,
                ICurrentUser current,
                IActivityWriter activity,
                INotificationWriter notify,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid actorId) return Results.Unauthorized();

                TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (todo is null) return Results.NotFound();
                TodoAccessResult accessResult = await access.GetAsync(todo, actorId, cancellationToken);
                if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();

                TodoComment? comment = await db.TodoComments.FirstOrDefaultAsync(row => row.Id == cid && row.TodoId == id, cancellationToken);
                if (comment is null || comment.DeletedAt is not null) return Results.NotFound();

                bool canModerate = accessResult.Membership is not null && workspaceAccess.Has(accessResult.Membership, WorkspacePermission.CommentModerate);
                if (comment.AuthorUserId != actorId && !canModerate)
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot edit this comment.").ToProblemDetails(http), statusCode: 403);

                Guid[] mentions = (request.MentionedUserIds ?? []).Distinct().ToArray();
                ErrorOr<bool> mentionValidation = await AddComment.ValidateMentionsAsync(db, todo, actorId, mentions, cancellationToken);
                if (mentionValidation.IsError)
                    return Results.Json(mentionValidation.Errors.ToProblemDetails(http), statusCode: mentionValidation.FirstError.ToStatusCode());

                Guid[] previousMentions = comment.MentionedUserIds;
                string previousBody = comment.Body;
                DateTimeOffset now = timeProvider.GetUtcNow();
                bool changed;
                try
                {
                    changed = comment.Edit(request.Body, mentions, now);
                }
                catch (InvalidOperationException exception)
                {
                    return Results.Json(Error.Validation("validation_failed", exception.Message).ToProblemDetails(http), statusCode: 400);
                }

                if (!changed) return Results.Ok(ToResponse(comment, actorId, current.Email));

                db.TodoCommentRevisions.Add(TodoCommentRevision.Create(comment.Id, previousBody, now));
                activity.Add(id, todo.WorkspaceId, actorId, ActivityType.CommentEdited);

                Guid[] newMentions = mentions.Where(mention => !previousMentions.Contains(mention) && mention != actorId).ToArray();
                foreach (Guid mention in newMentions)
                {
                    await notify.NotifyAsync(new NotificationDraft(
                        mention,
                        NotificationCategory.Mention,
                        "Mentioned in {title}",
                        new Dictionary<string, string> { ["title"] = todo.Title },
                        $"/todos/{id}",
                        $"comment:{comment.Id}"), cancellationToken);
                }

                await db.SaveChangesAsync(cancellationToken);
                return Results.Ok(ToResponse(comment, actorId, current.Email));
            }).RequireAuthorization();
        }

        private static CommentResponse ToResponse(TodoComment comment, Guid actorId, string? email) =>
            new(comment.Id, comment.TodoId, new CommentAuthor(actorId, email ?? "You"), comment.Body, comment.MentionedUserIds, comment.CreatedAt, comment.EditedAt);
    }
}

public static class DeleteComment
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/todos/{id:guid}/comments/{cid:guid}", async (
                Guid id,
                Guid cid,
                AppDbContext db,
                ITodoAccess access,
                IWorkspaceAccess workspaceAccess,
                ICurrentUser current,
                IActivityWriter activity,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid actorId) return Results.Unauthorized();

                TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (todo is null) return Results.NotFound();
                TodoAccessResult accessResult = await access.GetAsync(todo, actorId, cancellationToken);
                if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();

                TodoComment? comment = await db.TodoComments.FirstOrDefaultAsync(row => row.Id == cid && row.TodoId == id, cancellationToken);
                if (comment is null) return Results.NotFound();
                if (comment.DeletedAt is not null) return Results.NoContent();

                bool canModerate = accessResult.Membership is not null && workspaceAccess.Has(accessResult.Membership, WorkspacePermission.CommentModerate);
                if (comment.AuthorUserId != actorId && !canModerate)
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot delete this comment.").ToProblemDetails(http), statusCode: 403);

                comment.SoftDelete(actorId, timeProvider.GetUtcNow());
                activity.Add(id, todo.WorkspaceId, actorId, ActivityType.CommentDeleted);
                await db.SaveChangesAsync(cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}
