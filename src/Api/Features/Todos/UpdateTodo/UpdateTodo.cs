using System.Text.Json;

using Api.Common.Http;

using Api.Common.Validation;
using Api.Domain.Collaboration;
using Api.Domain.Organization;
using Api.Domain.Todos;
using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Collaboration;
using Api.Services.Scheduling;

using FluentValidation;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Todos.UpdateTodo;

public static class UpdateTodo
{
    public sealed class Request
    {
        private string? _title;
        private string? _description;
        private JsonElement? _priority;
        private JsonElement? _status;
        private DateTimeOffset? _dueAt;
        private Guid? _workspaceId;
        private Guid? _categoryId;

        public string? Title
        {
            get => _title;
            set { _title = value; TitleSet = true; }
        }
        public string? Description
        {
            get => _description;
            set { _description = value; DescriptionSet = true; }
        }
        public JsonElement? Priority
        {
            get => _priority;
            set { _priority = value; PrioritySet = true; }
        }
        public JsonElement? Status
        {
            get => _status;
            set { _status = value; StatusSet = true; }
        }
        public DateTimeOffset? DueAt
        {
            get => _dueAt;
            set { _dueAt = value; DueAtSet = true; }
        }
        public Guid? WorkspaceId
        {
            get => _workspaceId;
            set { _workspaceId = value; WorkspaceIdSet = true; }
        }
        public Guid? CategoryId
        {
            get => _categoryId;
            set { _categoryId = value; CategoryIdSet = true; }
        }

        [System.Text.Json.Serialization.JsonIgnore] public bool TitleSet { get; private set; }
        [System.Text.Json.Serialization.JsonIgnore] public bool DescriptionSet { get; private set; }
        [System.Text.Json.Serialization.JsonIgnore] public bool PrioritySet { get; private set; }
        [System.Text.Json.Serialization.JsonIgnore] public bool StatusSet { get; private set; }
        [System.Text.Json.Serialization.JsonIgnore] public bool DueAtSet { get; private set; }
        [System.Text.Json.Serialization.JsonIgnore] public bool WorkspaceIdSet { get; private set; }
        [System.Text.Json.Serialization.JsonIgnore] public bool CategoryIdSet { get; private set; }
    }

    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Title!).NotEmpty().MaximumLength(200).When(x => x.TitleSet);
            RuleFor(x => x.Description!).MaximumLength(10_000).When(x => x.DescriptionSet && x.Description is not null);
        }
    }

    public sealed record Response(
        Guid Id,
        string Title,
        string? Description,
        TodoPriority Priority,
        TodoStatus Status,
        DateTimeOffset? DueAt,
        Guid? WorkspaceId,
        Guid? CategoryId,
        DateTimeOffset UpdatedAt,
        uint Version);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPatch("/api/v1/todos/{id:guid}", async (
                Guid id,
                Request request,
                Handler handler,
                IAntiforgery antiforgery,
                HttpContext http) =>
            {
                try { await antiforgery.ValidateRequestAsync(http); }
                catch (AntiforgeryValidationException)
                {
                    var error = Error.Validation("antiforgery_invalid", "The antiforgery token is missing or invalid.");
                    return Results.Json(error.ToProblemDetails(http), statusCode: 400);
                }
                if (!http.Request.Headers.TryGetValue("If-Match", out var ifMatch)
                    || string.IsNullOrWhiteSpace(ifMatch.ToString()))
                {
                    var error = Error.Validation("if_match_required", "The If-Match header is required.");
                    return Results.Json(error.ToProblemDetails(http), statusCode: 400);
                }

                ErrorOr<Response> result = await handler.Handle(id, request, ifMatch.ToString(), http.RequestAborted);
                if (result.IsError)
                    return Results.Json(result.Errors.ToProblemDetails(http), statusCode: result.FirstError.ToStatusCode());
                Response response = result.Value;
                http.Response.Headers.ETag = $@"W/""{response.Version}""";
                return Results.Ok(response);
            }).RequireAuthorization().AddEndpointFilter<ValidationFilter>();
        }
    }

    public sealed class Handler(
        AppDbContext db,
        ICurrentUser currentUser,
        ITodoAccess access,
        IActivityWriter activityWriter,
        IReminderScheduler reminderScheduler,
        TimeProvider timeProvider)
    {
        public async Task<ErrorOr<Response>> Handle(Guid id, Request request, string ifMatch, CancellationToken cancellationToken)
        {
            if (currentUser.UserId is not Guid userId)
                return (Error.Unauthorized("unauthenticated", "Authentication is required."));

            TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (todo is null)
                return Hidden();

            TodoAccessResult accessResult = await access.GetAsync(todo, userId, cancellationToken);
            if (accessResult.View != AccessDecision.Allowed)
                return Hidden();
            if (accessResult.Membership?.WorkspaceStatus == WorkspaceStatus.Archived)
                return (Error.Conflict("workspace_archived", "The workspace is archived."));
            if (todo.ArchivedAt is not null)
                return (Error.Conflict("todo_archived", "The todo is archived."));
            if (accessResult.Edit != AccessDecision.Allowed)
                return (Error.Forbidden("permission_denied", "You cannot edit this todo."));

            if (request.WorkspaceIdSet && request.WorkspaceId != todo.WorkspaceId)
                return (Error.Validation("workspace_immutable", "A todo's workspace cannot be changed."));

            if (!TryParseEtag(ifMatch, out uint version) || todo.Version != version)
                return (Error.Conflict("concurrency_conflict", "The todo has changed."));

            if (request.CategoryIdSet && request.CategoryId is Guid categoryId)
            {
                ErrorOr<bool> categoryResult = await ValidateCategoryAsync(categoryId, todo.WorkspaceId, userId, cancellationToken);
                if (categoryResult.IsError)
                    return (categoryResult.FirstError);
            }

            DateTimeOffset now = timeProvider.GetUtcNow();
            string? titleBefore = todo.Title;
            string? descriptionBefore = todo.Description;
            TodoPriority priorityBefore = todo.Priority;
            TodoStatus statusBefore = todo.Status;
            DateTimeOffset? dueAtBefore = todo.DueAt;
            Guid? categoryBefore = todo.CategoryId;

            try
            {
                if (request.TitleSet)
                {
                    if (request.Title is null)
                        return (Error.Validation("todo_title_invalid", "Title must contain 1 to 200 characters."));
                    todo.UpdateTitle(request.Title, now);
                }
                if (request.DescriptionSet) todo.UpdateDescription(request.Description, now);
                if (request.PrioritySet && request.Priority.HasValue)
                {
                    JsonElement priorityElement = request.Priority.Value;
                    if (priorityElement.ValueKind != JsonValueKind.String
                        || !Enum.TryParse<TodoPriority>(priorityElement.GetString(), true, out TodoPriority priority)
                        || !Enum.IsDefined(priority))
                        return (Error.Validation("invalid_priority", "Priority is invalid."));
                    todo.UpdatePriority(priority, now);
                }
                if (request.StatusSet && request.Status.HasValue)
                {
                    JsonElement statusElement = request.Status.Value;
                    if (statusElement.ValueKind != JsonValueKind.String
                        || !Enum.TryParse<TodoStatus>(statusElement.GetString(), true, out TodoStatus status)
                        || !Enum.IsDefined(status))
                        return (Error.Validation("invalid_status", "Status is invalid."));
                    if (status == TodoStatus.Completed)
                        return (Error.Validation("use_complete_endpoint", "Use the dedicated complete endpoint."));
                    todo.UpdateStatusForPatch(status, now);
                }
                if (request.DueAtSet) todo.UpdateDueAt(request.DueAt, now);
                if (request.CategoryIdSet)
                {
                    if (request.CategoryId is Guid newCategoryId)
                        todo.AssignCategory(newCategoryId, now);
                    else
                        todo.ClearCategory(now);
                }

                List<string> changedFields = ChangedFields(
                    titleBefore, descriptionBefore, priorityBefore, statusBefore, dueAtBefore, categoryBefore, todo);
                if (changedFields.Count == 0)
                {
                    return (Respond(todo));
                }

                activityWriter.Add(todo.Id, todo.WorkspaceId, userId, ActivityType.TodoUpdated, new { fields = changedFields });
                if (dueAtBefore != todo.DueAt)
                    await reminderScheduler.OnTodoDueChangedAsync(todo, cancellationToken);

                await db.SaveChangesAsync(cancellationToken);
                return (Respond(todo));
            }
            catch (DbUpdateConcurrencyException)
            {
                return (Error.Conflict("concurrency_conflict", "The todo has changed."));
            }
            catch (InvalidOperationException ex)
            {
                if (ex.Message == "use_complete_endpoint")
                    return (Error.Validation("use_complete_endpoint", "Use the dedicated complete endpoint."));
                return (Error.Conflict("invalid_state_transition", ex.Message));
            }
        }

        private async Task<ErrorOr<bool>> ValidateCategoryAsync(
            Guid categoryId,
            Guid? workspaceId,
            Guid ownerId,
            CancellationToken cancellationToken)
        {
            Category? category = await db.Categories.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == categoryId, cancellationToken);
            if (category is null || category.DeletedAt is not null)
                return CategoryHidden();

            if (workspaceId is null)
            {
                if (category.Scope == OrganizationScope.Workspace)
                    return ScopeMismatch();
                if (category.OwnerUserId != ownerId)
                    return CategoryHidden();
            }
            else
            {
                if (category.Scope == OrganizationScope.Personal)
                    return ScopeMismatch();
                if (category.WorkspaceId != workspaceId)
                    return CategoryHidden();
            }

            return (true);
        }

        private static List<string> ChangedFields(
            string? titleBefore,
            string? descriptionBefore,
            TodoPriority priorityBefore,
            TodoStatus statusBefore,
            DateTimeOffset? dueAtBefore,
            Guid? categoryBefore,
            TodoItem todo)
        {
            List<string> changed = [];
            if (titleBefore != todo.Title) changed.Add("title");
            if (descriptionBefore != todo.Description) changed.Add("description");
            if (priorityBefore != todo.Priority) changed.Add("priority");
            if (statusBefore != todo.Status) changed.Add("status");
            if (dueAtBefore != todo.DueAt) changed.Add("dueAt");
            if (categoryBefore != todo.CategoryId) changed.Add("categoryId");
            return changed;
        }

        private static Response Respond(TodoItem todo) =>
            new(todo.Id, todo.Title, todo.Description, todo.Priority, todo.Status,
                todo.DueAt, todo.WorkspaceId, todo.CategoryId, todo.UpdatedAt, todo.Version);

        private static ErrorOr<bool> CategoryHidden() =>
            (Error.NotFound("not_found", "The requested category was not found."));

        private static ErrorOr<bool> ScopeMismatch() =>
            (Error.Validation("category_scope_mismatch", "The category scope does not match the todo scope."));

        private static ErrorOr<Response> Hidden() =>
            (Error.NotFound("not_found", "The requested todo was not found."));

        private static bool TryParseEtag(string value, out uint version)
        {
            version = 0;
            value = value.Trim();
            if (!value.StartsWith("W/\"", StringComparison.Ordinal) || !value.EndsWith('"'))
                return false;
            string inner = value[3..^1];
            return uint.TryParse(inner, out version);
        }
    }
}
