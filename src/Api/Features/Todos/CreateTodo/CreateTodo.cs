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
using Api.Services.Workspaces;

using FluentValidation;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Todos.CreateTodo;

public static class CreateTodo
{
    public sealed record Request(
        string? Title,
        string? Description,
        JsonElement Priority,
        DateTimeOffset? DueAt = null,
        Guid? WorkspaceId = null,
        Guid? CategoryId = null);

    public sealed record Response(
        Guid Id,
        string Title,
        string Description,
        TodoPriority Priority,
        TodoStatus Status,
        DateTimeOffset? DueAt,
        Guid? WorkspaceId,
        Guid? CategoryId,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        uint Version);

    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
            RuleFor(x => x.Description!).MaximumLength(10_000).When(x => x.Description is not null);
        }
    }

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/todos", async (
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

                ErrorOr<Response> result = await handler.Handle(request, http.RequestAborted);
                if (result.IsError)
                    return Results.Json(result.Errors.ToProblemDetails(http), statusCode: result.FirstError.ToStatusCode());
                Response response = result.Value;
                return Results.Created($"/api/v1/todos/{response.Id}", response);
            }).RequireAuthorization().AddEndpointFilter<ValidationFilter>();
        }
    }

    public sealed class Handler(
        AppDbContext db,
        ICurrentUser currentUser,
        IWorkspaceAccess workspaceAccess,
        IActivityWriter activityWriter,
        TimeProvider timeProvider)
    {
        public async Task<ErrorOr<Response>> Handle(Request request, CancellationToken cancellationToken)
        {
            if (currentUser.UserId is not Guid ownerId)
                return (Error.Unauthorized("unauthenticated", "Authentication is required."));

            TodoPriority priority = TodoPriority.Medium;
            if (request.Priority.ValueKind != JsonValueKind.Undefined
                && request.Priority.ValueKind != JsonValueKind.Null)
            {
                if (request.Priority.ValueKind != JsonValueKind.String
                    || !Enum.TryParse<TodoPriority>(request.Priority.GetString(), true, out TodoPriority parsedPriority)
                    || !Enum.IsDefined(parsedPriority))
                    return (Error.Validation("invalid_priority", "Priority is invalid."));
                priority = parsedPriority;
            }

            Guid? workspaceId = request.WorkspaceId;
            if (workspaceId is Guid wsId)
            {
                Membership? membership = await workspaceAccess.GetMembershipAsync(wsId, ownerId, cancellationToken);
                if (membership is null || !membership.IsActive)
                    return Hidden();
                if (membership.WorkspaceStatus == WorkspaceStatus.Archived)
                    return (Error.Conflict("workspace_archived", "The workspace is archived."));
                if (!workspaceAccess.Has(membership, WorkspacePermission.TodoCreate))
                    return (Error.Forbidden("permission_denied", "You cannot create todos in this workspace."));
            }

            Guid? categoryId = request.CategoryId;
            if (categoryId is Guid catId)
            {
                ErrorOr<bool> categoryResult = await ValidateCategoryAsync(catId, workspaceId, ownerId, cancellationToken);
                if (categoryResult.IsError)
                    return (categoryResult.FirstError);
            }

            ErrorOr<TodoItem> created = TodoItem.Create(
                ownerId, workspaceId, categoryId, request.Title, request.Description, priority, request.DueAt,
                timeProvider.GetUtcNow());
            if (created.IsError)
                return (created.FirstError);

            TodoItem todo = created.Value;
            db.TodoItems.Add(todo);
            activityWriter.Add(todo.Id, todo.WorkspaceId, ownerId, ActivityType.TodoCreated);
            await db.SaveChangesAsync(cancellationToken);
            return (new Response(
                todo.Id, todo.Title, todo.Description ?? "", todo.Priority, todo.Status,
                todo.DueAt, todo.WorkspaceId, todo.CategoryId, todo.CreatedAt, todo.UpdatedAt, todo.Version));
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

        private static ErrorOr<bool> CategoryHidden() =>
            (Error.NotFound("not_found", "The requested category was not found."));

        private static ErrorOr<bool> ScopeMismatch() =>
            (Error.Validation("category_scope_mismatch", "The category scope does not match the todo scope."));

        private static ErrorOr<Response> Hidden() =>
            (Error.NotFound("not_found", "The requested workspace was not found."));
    }
}
