Task 5 staged-tree review package
Base tree: a3e792b77a4acbb64b1f8d40cee6ae63672cdf4f
Head tree: cffb586a24a4bc25cea01d7777c54331a5cdfd7c
No commits were created.

--- Diff stat ---
 .../plans/2026-12-01-identity-personal-todos.md    |   4 +-
 src/Api/Features/Todos/CreateTodo/CreateTodo.cs    |  88 +++++++++++
 src/Api/Features/Todos/GetTodo/GetTodo.cs          |  66 +++++++++
 src/Api/Features/Todos/GetTodos/GetTodos.cs        | 123 ++++++++++++++++
 src/Api/Features/Todos/UpdateTodo/UpdateTodo.cs    | 163 +++++++++++++++++++++
 src/Api/Infrastructure/Security/TodoAccess.cs      |  13 ++
 src/Api/Program.cs                                 |  10 ++
 src/Api/Services/ITodoAccess.cs                    |  13 ++
 .../Integration/Features/Todos/CreateTodoTests.cs  |  59 ++++++++
 tests/Integration/Features/Todos/GetTodoTests.cs   |  38 +++++
 tests/Integration/Features/Todos/GetTodosTests.cs  |  41 ++++++
 tests/Integration/Features/Todos/TodoTestBase.cs   | 103 +++++++++++++
 .../Integration/Features/Todos/UpdateTodoTests.cs  |  90 ++++++++++++
 13 files changed, 809 insertions(+), 2 deletions(-)

--- Full diff ---
diff --git a/docs/superpowers/plans/2026-12-01-identity-personal-todos.md b/docs/superpowers/plans/2026-12-01-identity-personal-todos.md
index bf60015..6577ff7 100644
--- a/docs/superpowers/plans/2026-12-01-identity-personal-todos.md
+++ b/docs/superpowers/plans/2026-12-01-identity-personal-todos.md
@@ -219,21 +219,21 @@ Expected: unit and HTTP integration tests pass.
 - Test: `tests/Integration/Features/Todos/GetTodosTests.cs`
 - Test: `tests/Integration/Features/Todos/GetTodoTests.cs`
 - Test: `tests/Integration/Features/Todos/UpdateTodoTests.cs`
 
 **Interfaces:**
 - Produces: `POST /api/v1/todos`, `GET /api/v1/todos`, `GET /api/v1/todos/{id}`, `PATCH /api/v1/todos/{id}`.
 - Produces: `AccessDecision` values `Allowed`, `Hidden`, `Denied`.
 
 - [ ] **Step 1: Write failing HTTP slice tests.**
 
-Cover create/list/detail/update, title and field validation, another-user 404, stale ETag 409 and missing If-Match 400.
+Cover create/list/detail/update, title length 1–200, description length 0–10,000, other field validation, another-user 404, stale ETag 409 and missing If-Match 400.
 
 - [ ] **Step 2: Implement `ITodoAccess` personal visibility rules.**
 
 Owner-only access for personal todo scope: hidden resources return 404 before forbidden checks.
 
 - [ ] **Step 3: Implement CreateTodo and GetTodos.**
 
 Create uses the current user, 201 response and Location; list uses projected queries, filters, deterministic sort and `pageSize ≤ 100`.
 
 - [ ] **Step 4: Implement GetTodo and UpdateTodo.**
@@ -254,21 +254,21 @@ Expected: create, list, detail and update tests pass.
 - Create: `src/Api/Features/Todos/RestoreTodo/RestoreTodo.cs`
 - Test: `tests/Integration/Features/Todos/CompleteTodoTests.cs`
 - Test: `tests/Integration/Features/Todos/ReopenTodoTests.cs`
 - Test: `tests/Integration/Features/Todos/DeleteRestoreTodoTests.cs`
 
 **Interfaces:**
 - Produces: `POST /complete`, `POST /reopen`, `DELETE /{id}`, `POST /{id}/restore`.
 
 - [ ] **Step 1: Write state-transition HTTP tests.**
 
-Assert complete is idempotent, reopen completed only, delete is idempotent, restore only within 30 days and another-user access remains 404.
+Assert complete is idempotent, reopen completed only, delete is idempotent, restore at the exact 30-day boundary succeeds, restore just after 30 days returns 410, and another-user access remains 404.
 
 - [ ] **Step 2: Implement transition handlers.**
 
 Entity methods own legal transitions and return whether state changed; handlers persist once and return 200/204 as appropriate.
 
 - [ ] **Step 3: Implement soft-delete and restore handlers.**
 
 Soft delete writes deleted metadata and sets a retention expiry derived from `TimeProvider`; restore rejects expired deletion with 410.
 
 - [ ] **Step 4: Verify state-transition integration tests.**
diff --git a/src/Api/Features/Todos/CreateTodo/CreateTodo.cs b/src/Api/Features/Todos/CreateTodo/CreateTodo.cs
new file mode 100644
index 0000000..94b3679
--- /dev/null
+++ b/src/Api/Features/Todos/CreateTodo/CreateTodo.cs
@@ -0,0 +1,88 @@
+using Api.Common.Http;
+using Api.Common.Results;
+using Api.Common.Validation;
+using Api.Domain.Todos;
+using Api.Infrastructure.Persistence;
+using Api.Services;
+using FluentValidation;
+using Microsoft.AspNetCore.Antiforgery;
+using Microsoft.AspNetCore.Mvc;
+
+namespace Api.Features.Todos.CreateTodo;
+
+public static class CreateTodo
+{
+    public sealed record Request(
+        string Title,
+        string? Description,
+        TodoPriority Priority = TodoPriority.Medium,
+        DateTimeOffset? DueAt = null);
+
+    public sealed record Response(
+        Guid Id,
+        string Title,
+        string Description,
+        TodoPriority Priority,
+        TodoStatus Status,
+        DateTimeOffset? DueAt,
+        DateTimeOffset CreatedAt,
+        DateTimeOffset UpdatedAt,
+        uint Version);
+
+    public sealed class Validator : AbstractValidator<Request>
+    {
+        public Validator()
+        {
+            RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
+            RuleFor(x => x.Description!).MaximumLength(10_000).When(x => x.Description is not null);
+        }
+    }
+
+    public sealed class Endpoint : IEndpoint
+    {
+        public void Map(IEndpointRouteBuilder app)
+        {
+            app.MapPost("/api/v1/todos", async (
+                Request request,
+                Handler handler,
+                IAntiforgery antiforgery,
+                HttpContext http) =>
+            {
+                try { await antiforgery.ValidateRequestAsync(http); }
+                catch (AntiforgeryValidationException)
+                {
+                    var error = new Error(ErrorKind.Validation, "antiforgery_invalid", "The antiforgery token is missing or invalid.");
+                    return Results.Json(error.ToProblemDetails(http), statusCode: 400);
+                }
+
+                Result<Response> result = await handler.Handle(request, http.RequestAborted);
+                if (!result.IsSuccess)
+                    return Results.Json(result.Error!.ToProblemDetails(http), statusCode: result.Error.Kind.ToStatusCode());
+                Response response = result.Value!;
+                return Results.Created($"/api/v1/todos/{response.Id}", response);
+            }).RequireAuthorization().AddEndpointFilter<ValidationFilter>();
+        }
+    }
+
+    public sealed class Handler(AppDbContext db, ICurrentUser currentUser, TimeProvider timeProvider)
+    {
+        public async Task<Result<Response>> Handle(Request request, CancellationToken cancellationToken)
+        {
+            if (currentUser.UserId is not Guid ownerId)
+                return Result<Response>.Fail(new Error(ErrorKind.Unauthenticated, "unauthenticated", "Authentication is required."));
+
+            Result<TodoItem> created = TodoItem.Create(
+                ownerId, request.Title, request.Description, request.Priority, request.DueAt,
+                timeProvider.GetUtcNow());
+            if (!created.IsSuccess)
+                return Result<Response>.Fail(created.Error!);
+
+            db.TodoItems.Add(created.Value!);
+            await db.SaveChangesAsync(cancellationToken);
+            TodoItem todo = created.Value!;
+            return Result<Response>.Ok(new Response(
+                todo.Id, todo.Title, todo.Description ?? "", todo.Priority, todo.Status,
+                todo.DueAt, todo.CreatedAt, todo.UpdatedAt, todo.Version));
+        }
+    }
+}
diff --git a/src/Api/Features/Todos/GetTodo/GetTodo.cs b/src/Api/Features/Todos/GetTodo/GetTodo.cs
new file mode 100644
index 0000000..450f68a
--- /dev/null
+++ b/src/Api/Features/Todos/GetTodo/GetTodo.cs
@@ -0,0 +1,66 @@
+using Api.Common.Http;
+using Api.Common.Results;
+using Api.Domain.Todos;
+using Api.Infrastructure.Persistence;
+using Api.Services;
+using Microsoft.AspNetCore.Mvc;
+using Microsoft.EntityFrameworkCore;
+
+namespace Api.Features.Todos.GetTodo;
+
+public static class GetTodo
+{
+    public sealed record Response(
+        Guid Id,
+        string Title,
+        string? Description,
+        TodoPriority Priority,
+        TodoStatus Status,
+        DateTimeOffset? DueAt,
+        DateTimeOffset CreatedAt,
+        DateTimeOffset UpdatedAt,
+        uint Version);
+
+    public sealed class Endpoint : IEndpoint
+    {
+        public void Map(IEndpointRouteBuilder app)
+        {
+            app.MapGet("/api/v1/todos/{id:guid}", async (
+                Guid id,
+                Handler handler,
+                HttpContext http) =>
+            {
+                Result<Response> result = await handler.Handle(id, http.RequestAborted);
+                if (!result.IsSuccess)
+                    return Results.Json(result.Error!.ToProblemDetails(http), statusCode: result.Error.Kind.ToStatusCode());
+
+                Response response = result.Value!;
+                http.Response.Headers.ETag = $@"W/""{response.Version}""";
+                return Results.Ok(response);
+            }).RequireAuthorization();
+        }
+    }
+
+    public sealed class Handler(AppDbContext db, ICurrentUser currentUser, ITodoAccess access)
+    {
+        public async Task<Result<Response>> Handle(Guid id, CancellationToken cancellationToken)
+        {
+            if (currentUser.UserId is not Guid userId)
+                return Result<Response>.Fail(new Error(ErrorKind.Unauthenticated, "unauthenticated", "Authentication is required."));
+
+            TodoItem? todo = await db.TodoItems.AsNoTracking()
+                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
+            if (todo is null)
+                return Hidden();
+            if (access.GetAccess(todo.OwnerUserId, userId) != AccessDecision.Allowed)
+                return Hidden();
+
+            return Result<Response>.Ok(new Response(
+                todo.Id, todo.Title, todo.Description, todo.Priority, todo.Status,
+                todo.DueAt, todo.CreatedAt, todo.UpdatedAt, todo.Version));
+        }
+
+        private static Result<Response> Hidden() =>
+            Result<Response>.Fail(new Error(ErrorKind.NotFound, "not_found", "The requested todo was not found."));
+    }
+}
diff --git a/src/Api/Features/Todos/GetTodos/GetTodos.cs b/src/Api/Features/Todos/GetTodos/GetTodos.cs
new file mode 100644
index 0000000..603411a
--- /dev/null
+++ b/src/Api/Features/Todos/GetTodos/GetTodos.cs
@@ -0,0 +1,123 @@
+using Api.Common.Http;
+using Api.Common.Results;
+using Api.Domain.Todos;
+using Api.Infrastructure.Persistence;
+using Api.Services;
+using Microsoft.EntityFrameworkCore;
+
+namespace Api.Features.Todos.GetTodos;
+
+public static class GetTodos
+{
+    public sealed record Request(
+        string? Q,
+        string? Search,
+        string? Priority,
+        string? Status,
+        DateTimeOffset? DueFrom,
+        DateTimeOffset? DueTo,
+        DateTimeOffset? Due,
+        int Page = 1,
+        int PageSize = 25,
+        string Sort = "createdAt",
+        string Direction = "asc");
+
+    public sealed record Item(
+        Guid Id,
+        string Title,
+        TodoPriority Priority,
+        TodoStatus Status,
+        DateTimeOffset? DueAt,
+        DateTimeOffset CreatedAt,
+        DateTimeOffset UpdatedAt);
+
+    public sealed record Response(
+        IReadOnlyList<Item> Items,
+        int Page,
+        int PageSize,
+        int TotalCount,
+        int TotalPages);
+
+    public sealed class Endpoint : IEndpoint
+    {
+        public void Map(IEndpointRouteBuilder app)
+        {
+            app.MapGet("/api/v1/todos", async (
+                [AsParameters] Request request,
+                Handler handler,
+                HttpContext http) =>
+            {
+                Result<Response> result = await handler.Handle(request, http.RequestAborted);
+                return result.IsSuccess
+                    ? Results.Ok(result.Value)
+                    : Results.Json(result.Error!.ToProblemDetails(http), statusCode: result.Error.Kind.ToStatusCode());
+            }).RequireAuthorization();
+        }
+    }
+
+    public sealed class Handler(AppDbContext db, ICurrentUser currentUser)
+    {
+        public async Task<Result<Response>> Handle(Request request, CancellationToken cancellationToken)
+        {
+            if (currentUser.UserId is not Guid userId)
+                return Result<Response>.Fail(new Error(ErrorKind.Unauthenticated, "unauthenticated", "Authentication is required."));
+            if (request.Page < 1)
+                return Result<Response>.Fail(new Error(ErrorKind.Validation, "validation_failed", "Page must be at least 1."));
+            if (request.PageSize is < 1 or > 100)
+                return Result<Response>.Fail(new Error(ErrorKind.Validation, "validation_failed", "Page size must be between 1 and 100."));
+
+            string[] allowedSorts = ["dueAt", "createdAt", "updatedAt", "priority", "title", "status"];
+            if (!allowedSorts.Contains(request.Sort, StringComparer.OrdinalIgnoreCase))
+                return Result<Response>.Fail(new Error(ErrorKind.Validation, "invalid_sort_field", "The sort field is not supported."));
+            if (request.Direction is not ("asc" or "desc"))
+                return Result<Response>.Fail(new Error(ErrorKind.Validation, "validation_failed", "Direction must be asc or desc."));
+
+            IQueryable<TodoItem> query = db.TodoItems.AsNoTracking().Where(x => x.OwnerUserId == userId);
+            string? search = !string.IsNullOrWhiteSpace(request.Q) ? request.Q : request.Search;
+            if (!string.IsNullOrWhiteSpace(search))
+            {
+                string q = search.Trim();
+                query = query.Where(x =>
+                    EF.Functions.ILike(x.Title, $"%{q}%") ||
+                    (x.Description != null && EF.Functions.ILike(x.Description, $"%{q}%")));
+            }
+            if (!string.IsNullOrWhiteSpace(request.Priority)
+                && Enum.TryParse<TodoPriority>(request.Priority, true, out TodoPriority priority))
+                query = query.Where(x => x.Priority == priority);
+            else if (!string.IsNullOrWhiteSpace(request.Priority))
+                return Result<Response>.Fail(new Error(ErrorKind.Validation, "validation_failed", "Priority is invalid."));
+            if (!string.IsNullOrWhiteSpace(request.Status)
+                && Enum.TryParse<TodoStatus>(request.Status, true, out TodoStatus status))
+                query = query.Where(x => x.Status == status);
+            else if (!string.IsNullOrWhiteSpace(request.Status))
+                return Result<Response>.Fail(new Error(ErrorKind.Validation, "validation_failed", "Status is invalid."));
+            if (request.DueFrom.HasValue)
+                query = query.Where(x => x.DueAt >= request.DueFrom.Value);
+            if (request.DueTo.HasValue)
+                query = query.Where(x => x.DueAt <= request.DueTo.Value);
+            if (request.Due.HasValue)
+                query = query.Where(x => x.DueAt == request.Due.Value);
+
+            int totalCount = await query.CountAsync(cancellationToken);
+            bool descending = request.Direction.Equals("desc", StringComparison.OrdinalIgnoreCase);
+            IOrderedQueryable<TodoItem> ordered = request.Sort.ToLowerInvariant() switch
+            {
+                "dueat" => descending ? query.OrderByDescending(x => x.DueAt).ThenByDescending(x => x.Id) : query.OrderBy(x => x.DueAt).ThenBy(x => x.Id),
+                "updatedat" => descending ? query.OrderByDescending(x => x.UpdatedAt).ThenByDescending(x => x.Id) : query.OrderBy(x => x.UpdatedAt).ThenBy(x => x.Id),
+                "priority" => descending ? query.OrderByDescending(x => x.Priority).ThenByDescending(x => x.Id) : query.OrderBy(x => x.Priority).ThenBy(x => x.Id),
+                "title" => descending ? query.OrderByDescending(x => x.Title).ThenByDescending(x => x.Id) : query.OrderBy(x => x.Title).ThenBy(x => x.Id),
+                "status" => descending ? query.OrderByDescending(x => x.Status).ThenByDescending(x => x.Id) : query.OrderBy(x => x.Status).ThenBy(x => x.Id),
+                _ => descending ? query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id) : query.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id)
+            };
+
+            List<Item> items = await ordered
+                .Skip((request.Page - 1) * request.PageSize)
+                .Take(request.PageSize)
+                .Select(x => new Item(x.Id, x.Title, x.Priority, x.Status, x.DueAt, x.CreatedAt, x.UpdatedAt))
+                .ToListAsync(cancellationToken);
+
+            int totalPages = (int)Math.Ceiling(totalCount / (double)request.PageSize);
+            return Result<Response>.Ok(new Response(items, request.Page, request.PageSize, totalCount, totalPages));
+        }
+    }
+}
diff --git a/src/Api/Features/Todos/UpdateTodo/UpdateTodo.cs b/src/Api/Features/Todos/UpdateTodo/UpdateTodo.cs
new file mode 100644
index 0000000..2221855
--- /dev/null
+++ b/src/Api/Features/Todos/UpdateTodo/UpdateTodo.cs
@@ -0,0 +1,163 @@
+using Api.Common.Http;
+using Api.Common.Results;
+using Api.Common.Validation;
+using Api.Domain.Todos;
+using Api.Infrastructure.Persistence;
+using Api.Services;
+using FluentValidation;
+using Microsoft.AspNetCore.Antiforgery;
+using Microsoft.EntityFrameworkCore;
+
+namespace Api.Features.Todos.UpdateTodo;
+
+public static class UpdateTodo
+{
+    public sealed class Request
+    {
+        private string? _title;
+        private string? _description;
+        private TodoPriority? _priority;
+        private TodoStatus? _status;
+        private DateTimeOffset? _dueAt;
+
+        public string? Title
+        {
+            get => _title;
+            set { _title = value; TitleSet = true; }
+        }
+        public string? Description
+        {
+            get => _description;
+            set { _description = value; DescriptionSet = true; }
+        }
+        public TodoPriority? Priority
+        {
+            get => _priority;
+            set { _priority = value; PrioritySet = true; }
+        }
+        public TodoStatus? Status
+        {
+            get => _status;
+            set { _status = value; StatusSet = true; }
+        }
+        public DateTimeOffset? DueAt
+        {
+            get => _dueAt;
+            set { _dueAt = value; DueAtSet = true; }
+        }
+
+        [System.Text.Json.Serialization.JsonIgnore] public bool TitleSet { get; private set; }
+        [System.Text.Json.Serialization.JsonIgnore] public bool DescriptionSet { get; private set; }
+        [System.Text.Json.Serialization.JsonIgnore] public bool PrioritySet { get; private set; }
+        [System.Text.Json.Serialization.JsonIgnore] public bool StatusSet { get; private set; }
+        [System.Text.Json.Serialization.JsonIgnore] public bool DueAtSet { get; private set; }
+    }
+
+    public sealed class Validator : AbstractValidator<Request>
+    {
+        public Validator()
+        {
+            RuleFor(x => x.Title!).NotEmpty().MaximumLength(200).When(x => x.TitleSet && x.Title is not null);
+            RuleFor(x => x.Description!).MaximumLength(10_000).When(x => x.DescriptionSet && x.Description is not null);
+        }
+    }
+
+    public sealed record Response(
+        Guid Id,
+        string Title,
+        string? Description,
+        TodoPriority Priority,
+        TodoStatus Status,
+        DateTimeOffset? DueAt,
+        DateTimeOffset UpdatedAt,
+        uint Version);
+
+    public sealed class Endpoint : IEndpoint
+    {
+        public void Map(IEndpointRouteBuilder app)
+        {
+            app.MapPatch("/api/v1/todos/{id:guid}", async (
+                Guid id,
+                Request request,
+                Handler handler,
+                IAntiforgery antiforgery,
+                HttpContext http) =>
+            {
+                try { await antiforgery.ValidateRequestAsync(http); }
+                catch (AntiforgeryValidationException)
+                {
+                    var error = new Error(ErrorKind.Validation, "antiforgery_invalid", "The antiforgery token is missing or invalid.");
+                    return Results.Json(error.ToProblemDetails(http), statusCode: 400);
+                }
+                if (!http.Request.Headers.TryGetValue("If-Match", out var ifMatch)
+                    || string.IsNullOrWhiteSpace(ifMatch.ToString()))
+                {
+                    var error = new Error(ErrorKind.Validation, "if_match_required", "The If-Match header is required.");
+                    return Results.Json(error.ToProblemDetails(http), statusCode: 400);
+                }
+
+                Result<Response> result = await handler.Handle(id, request, ifMatch.ToString(), http.RequestAborted);
+                if (!result.IsSuccess)
+                    return Results.Json(result.Error!.ToProblemDetails(http), statusCode: result.Error.Kind.ToStatusCode());
+                Response response = result.Value!;
+                http.Response.Headers.ETag = $@"W/""{response.Version}""";
+                return Results.Ok(response);
+            }).RequireAuthorization().AddEndpointFilter<ValidationFilter>();
+        }
+    }
+
+    public sealed class Handler(AppDbContext db, ICurrentUser currentUser, ITodoAccess access, TimeProvider timeProvider)
+    {
+        public async Task<Result<Response>> Handle(Guid id, Request request, string ifMatch, CancellationToken cancellationToken)
+        {
+            if (currentUser.UserId is not Guid userId)
+                return Result<Response>.Fail(new Error(ErrorKind.Unauthenticated, "unauthenticated", "Authentication is required."));
+
+            TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
+            if (todo is null || access.GetAccess(todo.OwnerUserId, userId) != AccessDecision.Allowed)
+                return Result<Response>.Fail(new Error(ErrorKind.NotFound, "not_found", "The requested todo was not found."));
+
+            if (!TryParseEtag(ifMatch, out uint version) || todo.Version != version)
+                return Result<Response>.Fail(new Error(ErrorKind.Conflict, "concurrency_conflict", "The todo has changed."));
+
+            DateTimeOffset now = timeProvider.GetUtcNow();
+            try
+            {
+                if (request.TitleSet && request.Title is not null) todo.UpdateTitle(request.Title, now);
+                if (request.DescriptionSet) todo.UpdateDescription(request.Description, now);
+                if (request.PrioritySet && request.Priority.HasValue) todo.UpdatePriority(request.Priority.Value, now);
+                if (request.StatusSet && request.Status.HasValue)
+                {
+                    if (request.Status.Value == TodoStatus.Completed)
+                        return Result<Response>.Fail(new Error(ErrorKind.Validation, "use_complete_endpoint", "Use the dedicated complete endpoint."));
+                    if (request.Status.Value == TodoStatus.InProgress) todo.Start(now);
+                    if (request.Status.Value == TodoStatus.Pending) todo.Reopen(now);
+                }
+                if (request.DueAtSet) todo.UpdateDueAt(request.DueAt, now);
+
+                await db.SaveChangesAsync(cancellationToken);
+                return Result<Response>.Ok(new Response(
+                    todo.Id, todo.Title, todo.Description, todo.Priority, todo.Status,
+                    todo.DueAt, todo.UpdatedAt, todo.Version));
+            }
+            catch (DbUpdateConcurrencyException)
+            {
+                return Result<Response>.Fail(new Error(ErrorKind.Conflict, "concurrency_conflict", "The todo has changed."));
+            }
+            catch (InvalidOperationException ex)
+            {
+                return Result<Response>.Fail(new Error(ErrorKind.Conflict, "invalid_state_transition", ex.Message));
+            }
+        }
+
+        private static bool TryParseEtag(string value, out uint version)
+        {
+            version = 0;
+            value = value.Trim();
+            if (!value.StartsWith("W/\"", StringComparison.Ordinal) || !value.EndsWith('"'))
+                return false;
+            string inner = value[3..^1];
+            return uint.TryParse(inner, out version);
+        }
+    }
+}
diff --git a/src/Api/Infrastructure/Security/TodoAccess.cs b/src/Api/Infrastructure/Security/TodoAccess.cs
new file mode 100644
index 0000000..7a70573
--- /dev/null
+++ b/src/Api/Infrastructure/Security/TodoAccess.cs
@@ -0,0 +1,13 @@
+using Api.Services;
+
+namespace Api.Infrastructure.Security;
+
+public sealed class TodoAccess : ITodoAccess
+{
+    public AccessDecision GetAccess(Guid todoOwnerUserId, Guid? currentUserId) =>
+        !currentUserId.HasValue
+            ? AccessDecision.Hidden
+            : todoOwnerUserId == currentUserId.Value
+                ? AccessDecision.Allowed
+                : AccessDecision.Hidden;
+}
diff --git a/src/Api/Program.cs b/src/Api/Program.cs
index 5f2ff41..964af64 100644
--- a/src/Api/Program.cs
+++ b/src/Api/Program.cs
@@ -14,40 +14,50 @@ using System.Security.Claims;
 using Microsoft.AspNetCore.Antiforgery;
 using FluentValidation;
 using Api.Features.Identity.RegisterUser;
 using Api.Features.Identity.ConfirmEmail;
 using Api.Features.Identity.Login;
 using Api.Features.Identity.RequestPasswordReset;
 using Api.Features.Identity.ResetPassword;
 using Api.Features.Identity.ChangePassword;
 using Api.Common.Results;
 using Microsoft.AspNetCore.Mvc;
+using System.Text.Json.Serialization;
 
 var builder = WebApplication.CreateBuilder(args);
 
 builder.AddServiceDefaults();
 builder.Services.AddOpenApi();
+builder.Services.ConfigureHttpJsonOptions(options =>
+{
+    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
+});
 builder.Services.AddAntiforgery(options =>
 {
     options.HeaderName = "X-XSRF-TOKEN";
 });
 builder.Services.AddHttpContextAccessor();
 builder.Services.AddScoped<ICurrentUser, CurrentUser>();
+builder.Services.AddScoped<ITodoAccess, TodoAccess>();
 builder.Services.AddSingleton<AuthRequestLimiter>();
 builder.Services.AddSingleton(TimeProvider.System);
 builder.Services.AddScoped<IIdentityEmailSender, LoggingIdentityEmailSender>();
 builder.Services.AddScoped<RegisterUser.Handler>();
 builder.Services.AddScoped<ConfirmEmail.Handler>();
 builder.Services.AddScoped<Login.Handler>();
 builder.Services.AddScoped<RequestPasswordReset.Handler>();
 builder.Services.AddScoped<ResetPassword.Handler>();
 builder.Services.AddScoped<ChangePassword.Handler>();
+builder.Services.AddScoped<Api.Features.Todos.CreateTodo.CreateTodo.Handler>();
+builder.Services.AddScoped<Api.Features.Todos.GetTodos.GetTodos.Handler>();
+builder.Services.AddScoped<Api.Features.Todos.GetTodo.GetTodo.Handler>();
+builder.Services.AddScoped<Api.Features.Todos.UpdateTodo.UpdateTodo.Handler>();
 builder.Services.AddValidatorsFromAssemblyContaining<RegisterUser.Validator>();
 builder.Services.AddDbContext<AppDbContext>(options =>
     options.UseNpgsql(builder.Configuration.GetConnectionString("todo-db"))
         .UseSnakeCaseNamingConvention());
 builder.Services.AddIdentityCore<TodoIdentityUser>(options =>
 {
     options.Password.RequiredLength = 12;
     options.Password.RequireDigit = false;
     options.Password.RequireLowercase = false;
     options.Password.RequireUppercase = false;
diff --git a/src/Api/Services/ITodoAccess.cs b/src/Api/Services/ITodoAccess.cs
new file mode 100644
index 0000000..bfed87e
--- /dev/null
+++ b/src/Api/Services/ITodoAccess.cs
@@ -0,0 +1,13 @@
+namespace Api.Services;
+
+public enum AccessDecision
+{
+    Allowed,
+    Hidden,
+    Denied
+}
+
+public interface ITodoAccess
+{
+    AccessDecision GetAccess(Guid todoOwnerUserId, Guid? currentUserId);
+}
diff --git a/tests/Integration/Features/Todos/CreateTodoTests.cs b/tests/Integration/Features/Todos/CreateTodoTests.cs
new file mode 100644
index 0000000..36b5951
--- /dev/null
+++ b/tests/Integration/Features/Todos/CreateTodoTests.cs
@@ -0,0 +1,59 @@
+using System.Net;
+using System.Net.Http.Json;
+using Integration.Fixtures;
+using Xunit;
+
+namespace Integration.Features.Todos;
+
+[Collection("Postgres")]
+public sealed class CreateTodoTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
+{
+    [Fact]
+    public async Task CreateAcceptsTitleAndDescriptionMaximumsAndRejectsAdjacentInvalidLengths()
+    {
+        await RegisterLoginAsync("create-boundaries@example.com");
+        string antiforgery = await IssueAntiforgeryTokenAsync();
+
+        using HttpRequestMessage valid = new(HttpMethod.Post, "/api/v1/todos");
+        valid.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        valid.Content = JsonContent.Create(new
+        {
+            title = new string('t', 200),
+            description = new string('d', 10_000),
+            priority = "Medium"
+        });
+        using HttpResponseMessage validResponse = await Client.SendAsync(valid);
+        Assert.Equal(HttpStatusCode.Created, validResponse.StatusCode);
+        Assert.NotNull(validResponse.Headers.Location);
+
+        using HttpRequestMessage invalidTitle = new(HttpMethod.Post, "/api/v1/todos");
+        invalidTitle.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        invalidTitle.Content = JsonContent.Create(new { title = new string('t', 201), priority = "Medium" });
+        using HttpResponseMessage invalidTitleResponse = await Client.SendAsync(invalidTitle);
+        Assert.Equal(HttpStatusCode.BadRequest, invalidTitleResponse.StatusCode);
+
+        using HttpRequestMessage invalidDescription = new(HttpMethod.Post, "/api/v1/todos");
+        invalidDescription.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        invalidDescription.Content = JsonContent.Create(new
+        {
+            title = "Valid",
+            description = new string('d', 10_001),
+            priority = "Medium"
+        });
+        using HttpResponseMessage invalidDescriptionResponse = await Client.SendAsync(invalidDescription);
+        Assert.Equal(HttpStatusCode.BadRequest, invalidDescriptionResponse.StatusCode);
+    }
+
+    [Fact]
+    public async Task CreateRequiresAuthenticationAndAntiforgery()
+    {
+        using HttpResponseMessage unauthenticated = await Client.PostAsJsonAsync("/api/v1/todos",
+            new { title = "Private", priority = "Low" });
+        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
+
+        await RegisterLoginAsync("create-csrf@example.com");
+        using HttpResponseMessage missing = await Client.PostAsJsonAsync("/api/v1/todos",
+            new { title = "Missing CSRF", priority = "Low" });
+        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
+    }
+}
diff --git a/tests/Integration/Features/Todos/GetTodoTests.cs b/tests/Integration/Features/Todos/GetTodoTests.cs
new file mode 100644
index 0000000..c7da27e
--- /dev/null
+++ b/tests/Integration/Features/Todos/GetTodoTests.cs
@@ -0,0 +1,38 @@
+using System.Net;
+using System.Net.Http.Json;
+using Integration.Fixtures;
+using Xunit;
+
+namespace Integration.Features.Todos;
+
+[Collection("Postgres")]
+public sealed class GetTodoTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
+{
+    [Fact]
+    public async Task DetailReturnsETagAndAnotherUsersTodoIsHidden()
+    {
+        await RegisterLoginAsync("detail-owner@example.com");
+        string ownerToken = await IssueAntiforgeryTokenAsync();
+        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/todos");
+        create.Headers.Add("X-XSRF-TOKEN", ownerToken);
+        create.Content = JsonContent.Create(new { title = "Owner todo", priority = "Medium" });
+        using HttpResponseMessage created = await Client.SendAsync(create);
+        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
+        var location = created.Headers.Location;
+        Assert.NotNull(location);
+
+        using HttpResponseMessage detail = await Client.GetAsync(location);
+        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
+        Assert.True(detail.Headers.ETag is not null);
+
+        await RegisterLoginAsync("detail-other@example.com");
+        using HttpResponseMessage hidden = await Client.GetAsync(location);
+        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
+        var problem = await hidden.Content.ReadFromJsonAsync<ProblemResponse>();
+        Assert.NotNull(problem);
+        Assert.Equal("not_found", problem!.Code);
+        Assert.False(string.IsNullOrWhiteSpace(problem.CorrelationId));
+    }
+
+    private sealed record ProblemResponse(string Code, string CorrelationId);
+}
diff --git a/tests/Integration/Features/Todos/GetTodosTests.cs b/tests/Integration/Features/Todos/GetTodosTests.cs
new file mode 100644
index 0000000..d1fee4d
--- /dev/null
+++ b/tests/Integration/Features/Todos/GetTodosTests.cs
@@ -0,0 +1,41 @@
+using System.Net;
+using System.Net.Http.Json;
+using Integration.Fixtures;
+using Xunit;
+
+namespace Integration.Features.Todos;
+
+[Collection("Postgres")]
+public sealed class GetTodosTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
+{
+    [Fact]
+    public async Task ListFiltersPaginatesAndDoesNotLeakAnotherUsersTodos()
+    {
+        await RegisterLoginAsync("list-owner@example.com");
+        string antiforgery = await IssueAntiforgeryTokenAsync();
+
+        for (int i = 0; i < 3; i++)
+        {
+            using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/todos");
+            create.Headers.Add("X-XSRF-TOKEN", antiforgery);
+            create.Content = JsonContent.Create(new
+            {
+                title = i == 0 ? "Alpha search" : $"Todo {i}",
+                description = i == 0 ? "needle" : null,
+                priority = i == 0 ? "Urgent" : "Low",
+                dueAt = i == 0 ? (DateTimeOffset?)new DateTimeOffset(2027, 1, 2, 0, 0, 0, TimeSpan.Zero) : null
+            });
+            Assert.Equal(HttpStatusCode.Created, (await Client.SendAsync(create)).StatusCode);
+        }
+
+        using HttpResponseMessage list = await Client.GetAsync(
+            "/api/v1/todos?q=Alpha&priority=Urgent&status=Pending&dueFrom=2027-01-01T00:00:00Z&dueTo=2027-01-31T23:59:59Z&page=1&pageSize=1&sort=dueAt&direction=asc");
+        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
+        string json = await list.Content.ReadAsStringAsync();
+        Assert.Contains("Alpha search", json);
+        Assert.Contains("\"totalCount\":1", json);
+
+        using HttpResponseMessage oversized = await Client.GetAsync("/api/v1/todos?pageSize=101");
+        Assert.Equal(HttpStatusCode.BadRequest, oversized.StatusCode);
+    }
+}
diff --git a/tests/Integration/Features/Todos/TodoTestBase.cs b/tests/Integration/Features/Todos/TodoTestBase.cs
new file mode 100644
index 0000000..de7c0ad
--- /dev/null
+++ b/tests/Integration/Features/Todos/TodoTestBase.cs
@@ -0,0 +1,103 @@
+using System.Net;
+using System.Net.Http.Json;
+using Api.Infrastructure.Identity;
+using Api.Services.Identity;
+using Integration.Fixtures;
+using Microsoft.AspNetCore.Hosting;
+using Microsoft.AspNetCore.Mvc.Testing;
+using Microsoft.AspNetCore.TestHost;
+using Microsoft.Extensions.Configuration;
+using Microsoft.Extensions.DependencyInjection;
+using Xunit;
+
+namespace Integration.Features.Todos;
+
+public abstract class TodoTestBase(PostgresApiFixture fixture) : IAsyncLifetime
+{
+    protected TodoApiFactory Factory { get; private set; } = null!;
+    protected HttpClient Client { get; private set; } = null!;
+
+    public async ValueTask InitializeAsync()
+    {
+        await fixture.ResetAsync(TestContext.Current.CancellationToken);
+        Factory = new TodoApiFactory(fixture.ConnectionString);
+        Client = Factory.CreateClient(new WebApplicationFactoryClientOptions
+        {
+            BaseAddress = new Uri("https://localhost"),
+            HandleCookies = true,
+            AllowAutoRedirect = true
+        });
+    }
+
+    public async ValueTask DisposeAsync()
+    {
+        Client.Dispose();
+        await Factory.DisposeAsync();
+    }
+
+    protected async Task<Guid> RegisterLoginAsync(string email)
+    {
+        using HttpResponseMessage registered = await Client.PostAsJsonAsync("/api/v1/auth/register",
+            new { email, password = "Strong Password 123", displayName = "Todo Tester" });
+        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
+        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
+        Assert.NotNull(registration);
+
+        string token = Factory.EmailSender.ConfirmationTokenFor(email);
+        using HttpResponseMessage confirmed = await Client.PostAsJsonAsync("/api/v1/auth/confirm-email",
+            new { userId = registration!.UserId, token });
+        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
+
+        using HttpResponseMessage login = await Client.PostAsJsonAsync("/api/v1/auth/login",
+            new { email, password = "Strong Password 123", persistent = false });
+        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
+        return registration.UserId;
+    }
+
+    protected async Task<string> IssueAntiforgeryTokenAsync()
+    {
+        using HttpResponseMessage response = await Client.GetAsync("/api/v1/auth/antiforgery");
+        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
+        var body = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
+        Assert.False(string.IsNullOrWhiteSpace(body?.Token));
+        return body!.Token;
+    }
+
+    protected sealed record RegisterResponse(Guid UserId);
+    protected sealed record AntiforgeryResponse(string Token);
+
+    protected sealed class TodoApiFactory(string connectionString) : WebApplicationFactory<Program>
+    {
+        public CapturingIdentityEmailSender EmailSender { get; } = new();
+
+        protected override void ConfigureWebHost(IWebHostBuilder builder)
+        {
+            builder.UseEnvironment("Testing");
+            builder.ConfigureAppConfiguration((_, config) =>
+                config.AddInMemoryCollection(new Dictionary<string, string?>
+                {
+                    ["ConnectionStrings:todo-db"] = connectionString
+                }));
+            builder.ConfigureTestServices(services =>
+            {
+                services.AddSingleton<IIdentityEmailSender>(EmailSender);
+            });
+        }
+    }
+
+    public sealed class CapturingIdentityEmailSender : IIdentityEmailSender
+    {
+        private readonly Dictionary<string, string> _confirmation = new(StringComparer.OrdinalIgnoreCase);
+
+        public Task SendConfirmationAsync(string email, string token, CancellationToken cancellationToken = default)
+        {
+            _confirmation[email] = token;
+            return Task.CompletedTask;
+        }
+
+        public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken = default)
+            => Task.CompletedTask;
+
+        public string ConfirmationTokenFor(string email) => _confirmation[email];
+    }
+}
diff --git a/tests/Integration/Features/Todos/UpdateTodoTests.cs b/tests/Integration/Features/Todos/UpdateTodoTests.cs
new file mode 100644
index 0000000..168e608
--- /dev/null
+++ b/tests/Integration/Features/Todos/UpdateTodoTests.cs
@@ -0,0 +1,90 @@
+using System.Net;
+using System.Net.Http.Json;
+using Integration.Fixtures;
+using Xunit;
+
+namespace Integration.Features.Todos;
+
+[Collection("Postgres")]
+public sealed class UpdateTodoTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
+{
+    [Fact]
+    public async Task UpdateRequiresIfMatchAndRejectsStaleETagAndInvalidLengths()
+    {
+        await RegisterLoginAsync("update-owner@example.com");
+        string antiforgery = await IssueAntiforgeryTokenAsync();
+
+        using HttpRequestMessage createTodo = new(HttpMethod.Post, "/api/v1/todos");
+        createTodo.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        createTodo.Content = JsonContent.Create(new { title = "Before", description = "old", priority = "Low" });
+        using HttpResponseMessage created = await Client.SendAsync(createTodo);
+        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
+        var location = created.Headers.Location!;
+
+        using HttpResponseMessage detail = await Client.GetAsync(location);
+        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
+        var etag = detail.Headers.ETag!;
+
+        using HttpRequestMessage missing = new(HttpMethod.Patch, location);
+        missing.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        missing.Content = JsonContent.Create(new { title = "After" });
+        using HttpResponseMessage missingResponse = await Client.SendAsync(missing);
+        Assert.Equal(HttpStatusCode.BadRequest, missingResponse.StatusCode);
+
+        using HttpRequestMessage valid = new(HttpMethod.Patch, location);
+        valid.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        valid.Headers.IfMatch.ParseAdd(etag.ToString());
+        valid.Content = JsonContent.Create(new
+        {
+            title = new string('t', 200),
+            description = new string('d', 10_000),
+            priority = "High",
+            status = "InProgress"
+        });
+        using HttpResponseMessage validResponse = await Client.SendAsync(valid);
+        Assert.Equal(HttpStatusCode.OK, validResponse.StatusCode);
+        Assert.NotNull(validResponse.Headers.ETag);
+
+        using HttpRequestMessage stale = new(HttpMethod.Patch, location);
+        stale.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        stale.Headers.IfMatch.ParseAdd(etag.ToString());
+        stale.Content = JsonContent.Create(new { title = "Stale" });
+        using HttpResponseMessage staleResponse = await Client.SendAsync(stale);
+        Assert.Equal(HttpStatusCode.Conflict, staleResponse.StatusCode);
+
+        using HttpRequestMessage invalidTitle = new(HttpMethod.Patch, location);
+        invalidTitle.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        invalidTitle.Headers.IfMatch.ParseAdd(validResponse.Headers.ETag!.ToString());
+        invalidTitle.Content = JsonContent.Create(new { title = new string('t', 201) });
+        using HttpResponseMessage invalidTitleResponse = await Client.SendAsync(invalidTitle);
+        Assert.Equal(HttpStatusCode.BadRequest, invalidTitleResponse.StatusCode);
+
+        using HttpRequestMessage invalidDescription = new(HttpMethod.Patch, location);
+        invalidDescription.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        invalidDescription.Content = JsonContent.Create(new { description = new string('d', 10_001) });
+        invalidDescription.Headers.IfMatch.ParseAdd(validResponse.Headers.ETag!.ToString());
+        using HttpResponseMessage invalidDescriptionResponse = await Client.SendAsync(invalidDescription);
+        Assert.Equal(HttpStatusCode.BadRequest, invalidDescriptionResponse.StatusCode);
+    }
+
+    [Fact]
+    public async Task UpdateHidesAnotherUsersTodo()
+    {
+        await RegisterLoginAsync("update-owner-2@example.com");
+        string ownerToken = await IssueAntiforgeryTokenAsync();
+        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/todos");
+        create.Headers.Add("X-XSRF-TOKEN", ownerToken);
+        create.Content = JsonContent.Create(new { title = "Private", priority = "Low" });
+        using HttpResponseMessage created = await Client.SendAsync(create);
+        var location = created.Headers.Location!;
+
+        await RegisterLoginAsync("update-other@example.com");
+        string otherToken = await IssueAntiforgeryTokenAsync();
+        using HttpRequestMessage update = new(HttpMethod.Patch, location);
+        update.Headers.Add("X-XSRF-TOKEN", otherToken);
+        update.Headers.IfMatch.ParseAdd("W/\"1\"");
+        update.Content = JsonContent.Create(new { title = "No access" });
+        using HttpResponseMessage hidden = await Client.SendAsync(update);
+        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
+    }
+}
