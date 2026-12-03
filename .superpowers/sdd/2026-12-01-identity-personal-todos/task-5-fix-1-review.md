Task 5 fix round 1 staged-tree review package
Fix base tree: cffb586a24a4bc25cea01d7777c54331a5cdfd7c
Head tree: 39d97ca7566bbb2c0589a364a71d356bfd04b23d
No commits were created.

--- Diff stat ---
 src/Api/Domain/Todos/TodoItem.cs                   |  21 +++
 src/Api/Features/Todos/CreateTodo/CreateTodo.cs    |  18 ++-
 src/Api/Features/Todos/GetTodos/GetTodos.cs        |   8 +-
 src/Api/Features/Todos/UpdateTodo/UpdateTodo.cs    |  40 ++++--
 src/Api/Program.cs                                 |   2 +-
 .../Integration/Features/Todos/CreateTodoTests.cs  |  24 ++++
 tests/Integration/Features/Todos/GetTodosTests.cs  |  17 +++
 .../Integration/Features/Todos/UpdateTodoTests.cs  | 143 +++++++++++++++++++++
 tests/Unit/Domain/TodoItemTests.cs                 |  21 +++
 9 files changed, 277 insertions(+), 17 deletions(-)

--- Full diff ---
diff --git a/src/Api/Domain/Todos/TodoItem.cs b/src/Api/Domain/Todos/TodoItem.cs
index 8ed26ff..893912e 100644
--- a/src/Api/Domain/Todos/TodoItem.cs
+++ b/src/Api/Domain/Todos/TodoItem.cs
@@ -75,20 +75,41 @@ public sealed class TodoItem
         UpdatedAt = now;
     }
 
     public void UpdatePriority(TodoPriority priority, DateTimeOffset now)
     {
         EnsureEditable();
         Priority = priority;
         UpdatedAt = now;
     }
 
+    public void UpdateStatusForPatch(TodoStatus status, DateTimeOffset now)
+    {
+        EnsureEditable();
+        if (status == TodoStatus.Completed)
+            throw new InvalidOperationException("use_complete_endpoint");
+        if (Status == TodoStatus.Pending && status == TodoStatus.InProgress)
+        {
+            Status = TodoStatus.InProgress;
+            UpdatedAt = now;
+            return;
+        }
+        if (Status == TodoStatus.InProgress && status == TodoStatus.Pending)
+        {
+            Status = TodoStatus.Pending;
+            UpdatedAt = now;
+            return;
+        }
+        if (Status == status) return;
+        throw new InvalidOperationException("invalid_state_transition");
+    }
+
     public void UpdateDueAt(DateTimeOffset? dueAt, DateTimeOffset now)
     {
         EnsureEditable();
         DueAt = dueAt;
         UpdatedAt = now;
     }
 
     public bool Start(DateTimeOffset now)
     {
         EnsureEditable();
diff --git a/src/Api/Features/Todos/CreateTodo/CreateTodo.cs b/src/Api/Features/Todos/CreateTodo/CreateTodo.cs
index 94b3679..95b5428 100644
--- a/src/Api/Features/Todos/CreateTodo/CreateTodo.cs
+++ b/src/Api/Features/Todos/CreateTodo/CreateTodo.cs
@@ -1,28 +1,29 @@
 using Api.Common.Http;
 using Api.Common.Results;
 using Api.Common.Validation;
 using Api.Domain.Todos;
 using Api.Infrastructure.Persistence;
 using Api.Services;
 using FluentValidation;
 using Microsoft.AspNetCore.Antiforgery;
 using Microsoft.AspNetCore.Mvc;
+using System.Text.Json;
 
 namespace Api.Features.Todos.CreateTodo;
 
 public static class CreateTodo
 {
     public sealed record Request(
-        string Title,
+        string? Title,
         string? Description,
-        TodoPriority Priority = TodoPriority.Medium,
+        JsonElement Priority,
         DateTimeOffset? DueAt = null);
 
     public sealed record Response(
         Guid Id,
         string Title,
         string Description,
         TodoPriority Priority,
         TodoStatus Status,
         DateTimeOffset? DueAt,
         DateTimeOffset CreatedAt,
@@ -64,22 +65,33 @@ public static class CreateTodo
         }
     }
 
     public sealed class Handler(AppDbContext db, ICurrentUser currentUser, TimeProvider timeProvider)
     {
         public async Task<Result<Response>> Handle(Request request, CancellationToken cancellationToken)
         {
             if (currentUser.UserId is not Guid ownerId)
                 return Result<Response>.Fail(new Error(ErrorKind.Unauthenticated, "unauthenticated", "Authentication is required."));
 
+            TodoPriority priority = TodoPriority.Medium;
+            if (request.Priority.ValueKind != JsonValueKind.Undefined
+                && request.Priority.ValueKind != JsonValueKind.Null)
+            {
+                if (request.Priority.ValueKind != JsonValueKind.String
+                    || !Enum.TryParse<TodoPriority>(request.Priority.GetString(), true, out TodoPriority parsedPriority)
+                    || !Enum.IsDefined(parsedPriority))
+                    return Result<Response>.Fail(new Error(ErrorKind.Validation, "invalid_priority", "Priority is invalid."));
+                priority = parsedPriority;
+            }
+
             Result<TodoItem> created = TodoItem.Create(
-                ownerId, request.Title, request.Description, request.Priority, request.DueAt,
+                ownerId, request.Title, request.Description, priority, request.DueAt,
                 timeProvider.GetUtcNow());
             if (!created.IsSuccess)
                 return Result<Response>.Fail(created.Error!);
 
             db.TodoItems.Add(created.Value!);
             await db.SaveChangesAsync(cancellationToken);
             TodoItem todo = created.Value!;
             return Result<Response>.Ok(new Response(
                 todo.Id, todo.Title, todo.Description ?? "", todo.Priority, todo.Status,
                 todo.DueAt, todo.CreatedAt, todo.UpdatedAt, todo.Version));
diff --git a/src/Api/Features/Todos/GetTodos/GetTodos.cs b/src/Api/Features/Todos/GetTodos/GetTodos.cs
index 603411a..325c5a0 100644
--- a/src/Api/Features/Todos/GetTodos/GetTodos.cs
+++ b/src/Api/Features/Todos/GetTodos/GetTodos.cs
@@ -75,26 +75,30 @@ public static class GetTodos
             IQueryable<TodoItem> query = db.TodoItems.AsNoTracking().Where(x => x.OwnerUserId == userId);
             string? search = !string.IsNullOrWhiteSpace(request.Q) ? request.Q : request.Search;
             if (!string.IsNullOrWhiteSpace(search))
             {
                 string q = search.Trim();
                 query = query.Where(x =>
                     EF.Functions.ILike(x.Title, $"%{q}%") ||
                     (x.Description != null && EF.Functions.ILike(x.Description, $"%{q}%")));
             }
             if (!string.IsNullOrWhiteSpace(request.Priority)
-                && Enum.TryParse<TodoPriority>(request.Priority, true, out TodoPriority priority))
+                && Enum.TryParse<TodoPriority>(request.Priority, true, out TodoPriority priority)
+                && Enum.IsDefined(priority)
+                && !request.Priority.Any(char.IsDigit))
                 query = query.Where(x => x.Priority == priority);
             else if (!string.IsNullOrWhiteSpace(request.Priority))
                 return Result<Response>.Fail(new Error(ErrorKind.Validation, "validation_failed", "Priority is invalid."));
             if (!string.IsNullOrWhiteSpace(request.Status)
-                && Enum.TryParse<TodoStatus>(request.Status, true, out TodoStatus status))
+                && Enum.TryParse<TodoStatus>(request.Status, true, out TodoStatus status)
+                && Enum.IsDefined(status)
+                && !request.Status.Any(char.IsDigit))
                 query = query.Where(x => x.Status == status);
             else if (!string.IsNullOrWhiteSpace(request.Status))
                 return Result<Response>.Fail(new Error(ErrorKind.Validation, "validation_failed", "Status is invalid."));
             if (request.DueFrom.HasValue)
                 query = query.Where(x => x.DueAt >= request.DueFrom.Value);
             if (request.DueTo.HasValue)
                 query = query.Where(x => x.DueAt <= request.DueTo.Value);
             if (request.Due.HasValue)
                 query = query.Where(x => x.DueAt == request.Due.Value);
 
diff --git a/src/Api/Features/Todos/UpdateTodo/UpdateTodo.cs b/src/Api/Features/Todos/UpdateTodo/UpdateTodo.cs
index 2221855..f7d4997 100644
--- a/src/Api/Features/Todos/UpdateTodo/UpdateTodo.cs
+++ b/src/Api/Features/Todos/UpdateTodo/UpdateTodo.cs
@@ -1,48 +1,49 @@
 using Api.Common.Http;
 using Api.Common.Results;
 using Api.Common.Validation;
 using Api.Domain.Todos;
 using Api.Infrastructure.Persistence;
 using Api.Services;
 using FluentValidation;
 using Microsoft.AspNetCore.Antiforgery;
 using Microsoft.EntityFrameworkCore;
+using System.Text.Json;
 
 namespace Api.Features.Todos.UpdateTodo;
 
 public static class UpdateTodo
 {
     public sealed class Request
     {
         private string? _title;
         private string? _description;
-        private TodoPriority? _priority;
-        private TodoStatus? _status;
+        private JsonElement? _priority;
+        private JsonElement? _status;
         private DateTimeOffset? _dueAt;
 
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
-        public TodoPriority? Priority
+        public JsonElement? Priority
         {
             get => _priority;
             set { _priority = value; PrioritySet = true; }
         }
-        public TodoStatus? Status
+        public JsonElement? Status
         {
             get => _status;
             set { _status = value; StatusSet = true; }
         }
         public DateTimeOffset? DueAt
         {
             get => _dueAt;
             set { _dueAt = value; DueAtSet = true; }
         }
 
@@ -50,21 +51,21 @@ public static class UpdateTodo
         [System.Text.Json.Serialization.JsonIgnore] public bool DescriptionSet { get; private set; }
         [System.Text.Json.Serialization.JsonIgnore] public bool PrioritySet { get; private set; }
         [System.Text.Json.Serialization.JsonIgnore] public bool StatusSet { get; private set; }
         [System.Text.Json.Serialization.JsonIgnore] public bool DueAtSet { get; private set; }
     }
 
     public sealed class Validator : AbstractValidator<Request>
     {
         public Validator()
         {
-            RuleFor(x => x.Title!).NotEmpty().MaximumLength(200).When(x => x.TitleSet && x.Title is not null);
+            RuleFor(x => x.Title!).NotEmpty().MaximumLength(200).When(x => x.TitleSet);
             RuleFor(x => x.Description!).MaximumLength(10_000).When(x => x.DescriptionSet && x.Description is not null);
         }
     }
 
     public sealed record Response(
         Guid Id,
         string Title,
         string? Description,
         TodoPriority Priority,
         TodoStatus Status,
@@ -116,43 +117,60 @@ public static class UpdateTodo
             TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
             if (todo is null || access.GetAccess(todo.OwnerUserId, userId) != AccessDecision.Allowed)
                 return Result<Response>.Fail(new Error(ErrorKind.NotFound, "not_found", "The requested todo was not found."));
 
             if (!TryParseEtag(ifMatch, out uint version) || todo.Version != version)
                 return Result<Response>.Fail(new Error(ErrorKind.Conflict, "concurrency_conflict", "The todo has changed."));
 
             DateTimeOffset now = timeProvider.GetUtcNow();
             try
             {
-                if (request.TitleSet && request.Title is not null) todo.UpdateTitle(request.Title, now);
+                if (request.TitleSet)
+                {
+                    if (request.Title is null)
+                        return Result<Response>.Fail(new Error(ErrorKind.Validation, "todo_title_invalid", "Title must contain 1 to 200 characters."));
+                    todo.UpdateTitle(request.Title, now);
+                }
                 if (request.DescriptionSet) todo.UpdateDescription(request.Description, now);
-                if (request.PrioritySet && request.Priority.HasValue) todo.UpdatePriority(request.Priority.Value, now);
+                if (request.PrioritySet && request.Priority.HasValue)
+                {
+                    JsonElement priorityElement = request.Priority.Value;
+                    if (priorityElement.ValueKind != JsonValueKind.String
+                        || !Enum.TryParse<TodoPriority>(priorityElement.GetString(), true, out TodoPriority priority)
+                        || !Enum.IsDefined(priority))
+                        return Result<Response>.Fail(new Error(ErrorKind.Validation, "invalid_priority", "Priority is invalid."));
+                    todo.UpdatePriority(priority, now);
+                }
                 if (request.StatusSet && request.Status.HasValue)
                 {
-                    if (request.Status.Value == TodoStatus.Completed)
-                        return Result<Response>.Fail(new Error(ErrorKind.Validation, "use_complete_endpoint", "Use the dedicated complete endpoint."));
-                    if (request.Status.Value == TodoStatus.InProgress) todo.Start(now);
-                    if (request.Status.Value == TodoStatus.Pending) todo.Reopen(now);
+                    JsonElement statusElement = request.Status.Value;
+                    if (statusElement.ValueKind != JsonValueKind.String
+                        || !Enum.TryParse<TodoStatus>(statusElement.GetString(), true, out TodoStatus status)
+                        || !Enum.IsDefined(status))
+                        return Result<Response>.Fail(new Error(ErrorKind.Validation, "invalid_status", "Status is invalid."));
+                    todo.UpdateStatusForPatch(status, now);
                 }
                 if (request.DueAtSet) todo.UpdateDueAt(request.DueAt, now);
 
                 await db.SaveChangesAsync(cancellationToken);
                 return Result<Response>.Ok(new Response(
                     todo.Id, todo.Title, todo.Description, todo.Priority, todo.Status,
                     todo.DueAt, todo.UpdatedAt, todo.Version));
             }
             catch (DbUpdateConcurrencyException)
             {
                 return Result<Response>.Fail(new Error(ErrorKind.Conflict, "concurrency_conflict", "The todo has changed."));
             }
             catch (InvalidOperationException ex)
             {
+                if (ex.Message == "use_complete_endpoint")
+                    return Result<Response>.Fail(new Error(ErrorKind.Validation, "use_complete_endpoint", "Use the dedicated complete endpoint."));
                 return Result<Response>.Fail(new Error(ErrorKind.Conflict, "invalid_state_transition", ex.Message));
             }
         }
 
         private static bool TryParseEtag(string value, out uint version)
         {
             version = 0;
             value = value.Trim();
             if (!value.StartsWith("W/\"", StringComparison.Ordinal) || !value.EndsWith('"'))
                 return false;
diff --git a/src/Api/Program.cs b/src/Api/Program.cs
index 964af64..bef53d4 100644
--- a/src/Api/Program.cs
+++ b/src/Api/Program.cs
@@ -22,21 +22,21 @@ using Api.Features.Identity.ChangePassword;
 using Api.Common.Results;
 using Microsoft.AspNetCore.Mvc;
 using System.Text.Json.Serialization;
 
 var builder = WebApplication.CreateBuilder(args);
 
 builder.AddServiceDefaults();
 builder.Services.AddOpenApi();
 builder.Services.ConfigureHttpJsonOptions(options =>
 {
-    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
+    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
 });
 builder.Services.AddAntiforgery(options =>
 {
     options.HeaderName = "X-XSRF-TOKEN";
 });
 builder.Services.AddHttpContextAccessor();
 builder.Services.AddScoped<ICurrentUser, CurrentUser>();
 builder.Services.AddScoped<ITodoAccess, TodoAccess>();
 builder.Services.AddSingleton<AuthRequestLimiter>();
 builder.Services.AddSingleton(TimeProvider.System);
diff --git a/tests/Integration/Features/Todos/CreateTodoTests.cs b/tests/Integration/Features/Todos/CreateTodoTests.cs
index 36b5951..82b2ffc 100644
--- a/tests/Integration/Features/Todos/CreateTodoTests.cs
+++ b/tests/Integration/Features/Todos/CreateTodoTests.cs
@@ -1,12 +1,14 @@
+using System.Text;
 using System.Net;
 using System.Net.Http.Json;
+using System.Text.Json;
 using Integration.Fixtures;
 using Xunit;
 
 namespace Integration.Features.Todos;
 
 [Collection("Postgres")]
 public sealed class CreateTodoTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
 {
     [Fact]
     public async Task CreateAcceptsTitleAndDescriptionMaximumsAndRejectsAdjacentInvalidLengths()
@@ -49,11 +51,33 @@ public sealed class CreateTodoTests(PostgresApiFixture fixture) : TodoTestBase(f
     {
         using HttpResponseMessage unauthenticated = await Client.PostAsJsonAsync("/api/v1/todos",
             new { title = "Private", priority = "Low" });
         Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
 
         await RegisterLoginAsync("create-csrf@example.com");
         using HttpResponseMessage missing = await Client.PostAsJsonAsync("/api/v1/todos",
             new { title = "Missing CSRF", priority = "Low" });
         Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
     }
+
+    [Fact]
+    public async Task CreateRejectsNumericAndOutOfRangeEnums()
+    {
+        await RegisterLoginAsync("create-enums@example.com");
+        string antiforgery = await IssueAntiforgeryTokenAsync();
+
+        foreach (string json in new[]
+        {
+            """{"title":"Numeric","priority":999}""",
+            """{"title":"Numeric","priority":1}"""
+        })
+        {
+            using HttpRequestMessage request = new(HttpMethod.Post, "/api/v1/todos");
+            request.Headers.Add("X-XSRF-TOKEN", antiforgery);
+            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
+            using HttpResponseMessage response = await Client.SendAsync(request);
+            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
+        }
+    }
+
+    private sealed record ProblemResponse(string Code, string CorrelationId);
 }
diff --git a/tests/Integration/Features/Todos/GetTodosTests.cs b/tests/Integration/Features/Todos/GetTodosTests.cs
index d1fee4d..f751788 100644
--- a/tests/Integration/Features/Todos/GetTodosTests.cs
+++ b/tests/Integration/Features/Todos/GetTodosTests.cs
@@ -31,11 +31,28 @@ public sealed class GetTodosTests(PostgresApiFixture fixture) : TodoTestBase(fix
         using HttpResponseMessage list = await Client.GetAsync(
             "/api/v1/todos?q=Alpha&priority=Urgent&status=Pending&dueFrom=2027-01-01T00:00:00Z&dueTo=2027-01-31T23:59:59Z&page=1&pageSize=1&sort=dueAt&direction=asc");
         Assert.Equal(HttpStatusCode.OK, list.StatusCode);
         string json = await list.Content.ReadAsStringAsync();
         Assert.Contains("Alpha search", json);
         Assert.Contains("\"totalCount\":1", json);
 
         using HttpResponseMessage oversized = await Client.GetAsync("/api/v1/todos?pageSize=101");
         Assert.Equal(HttpStatusCode.BadRequest, oversized.StatusCode);
     }
+
+    [Fact]
+    public async Task ListRejectsInvalidEnumFilterValues()
+    {
+        await RegisterLoginAsync("list-enums@example.com");
+
+        foreach (string path in new[]
+        {
+            "/api/v1/todos?priority=999",
+            "/api/v1/todos?status=Unknown",
+            "/api/v1/todos?priority=123&status=InProgress"
+        })
+        {
+            using HttpResponseMessage response = await Client.GetAsync(path);
+            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
+        }
+    }
 }
diff --git a/tests/Integration/Features/Todos/UpdateTodoTests.cs b/tests/Integration/Features/Todos/UpdateTodoTests.cs
index 168e608..2d443cf 100644
--- a/tests/Integration/Features/Todos/UpdateTodoTests.cs
+++ b/tests/Integration/Features/Todos/UpdateTodoTests.cs
@@ -1,12 +1,13 @@
 using System.Net;
 using System.Net.Http.Json;
+using System.Text;
 using Integration.Fixtures;
 using Xunit;
 
 namespace Integration.Features.Todos;
 
 [Collection("Postgres")]
 public sealed class UpdateTodoTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
 {
     [Fact]
     public async Task UpdateRequiresIfMatchAndRejectsStaleETagAndInvalidLengths()
@@ -80,11 +81,153 @@ public sealed class UpdateTodoTests(PostgresApiFixture fixture) : TodoTestBase(f
 
         await RegisterLoginAsync("update-other@example.com");
         string otherToken = await IssueAntiforgeryTokenAsync();
         using HttpRequestMessage update = new(HttpMethod.Patch, location);
         update.Headers.Add("X-XSRF-TOKEN", otherToken);
         update.Headers.IfMatch.ParseAdd("W/\"1\"");
         update.Content = JsonContent.Create(new { title = "No access" });
         using HttpResponseMessage hidden = await Client.SendAsync(update);
         Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
     }
+
+    [Fact]
+    public async Task PatchRejectsTitleNullAndClearsDescriptionAndDueAt()
+    {
+        await RegisterLoginAsync("update-clear@example.com");
+        string antiforgery = await IssueAntiforgeryTokenAsync();
+
+        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/todos");
+        create.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        create.Content = JsonContent.Create(new
+        {
+            title = "Clearable",
+            description = "old",
+            dueAt = new DateTimeOffset(2027, 1, 2, 0, 0, 0, TimeSpan.Zero),
+            priority = "Low"
+        });
+        using HttpResponseMessage created = await Client.SendAsync(create);
+        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
+        Uri location = created.Headers.Location!;
+        using HttpResponseMessage detail = await Client.GetAsync(location);
+        string etag = detail.Headers.ETag!.ToString();
+
+        using HttpRequestMessage titleNull = new(HttpMethod.Patch, location);
+        titleNull.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        titleNull.Headers.IfMatch.ParseAdd(etag);
+        titleNull.Content = new StringContent("""{"title":null}""", Encoding.UTF8, "application/json");
+        using HttpResponseMessage titleNullResponse = await Client.SendAsync(titleNull);
+        Assert.Equal(HttpStatusCode.BadRequest, titleNullResponse.StatusCode);
+
+        using HttpRequestMessage clear = new(HttpMethod.Patch, location);
+        clear.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        clear.Headers.IfMatch.ParseAdd(etag);
+        clear.Content = new StringContent("""{"description":null,"dueAt":null}""", Encoding.UTF8, "application/json");
+        using HttpResponseMessage clearResponse = await Client.SendAsync(clear);
+        Assert.Equal(HttpStatusCode.OK, clearResponse.StatusCode);
+
+        using HttpResponseMessage clearedDetail = await Client.GetAsync(location);
+        Assert.Equal(HttpStatusCode.OK, clearedDetail.StatusCode);
+        string json = await clearedDetail.Content.ReadAsStringAsync();
+        Assert.Contains("\"description\":null", json);
+        Assert.Contains("\"dueAt\":null", json);
+    }
+
+    [Fact]
+    public async Task PatchRejectsNumericEnumsAndCompletedTransitions()
+    {
+        await RegisterLoginAsync("update-enums@example.com");
+        string antiforgery = await IssueAntiforgeryTokenAsync();
+
+        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/todos");
+        create.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        create.Content = JsonContent.Create(new { title = "Enum todo", priority = "Low" });
+        using HttpResponseMessage created = await Client.SendAsync(create);
+        Uri location = created.Headers.Location!;
+        using HttpResponseMessage detail = await Client.GetAsync(location);
+        string etag = detail.Headers.ETag!.ToString();
+
+        foreach (string json in new[]
+        {
+            """{"priority":999}""",
+            """{"status":999}""",
+            """{"status":"Completed"}"""
+        })
+        {
+            using HttpRequestMessage request = new(HttpMethod.Patch, location);
+            request.Headers.Add("X-XSRF-TOKEN", antiforgery);
+            request.Headers.IfMatch.ParseAdd(etag);
+            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
+            using HttpResponseMessage response = await Client.SendAsync(request);
+            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
+        }
+    }
+
+    [Fact]
+    public async Task InProgressCanMoveBackToPending()
+    {
+        await RegisterLoginAsync("update-status@example.com");
+        string antiforgery = await IssueAntiforgeryTokenAsync();
+        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/todos");
+        create.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        create.Content = JsonContent.Create(new { title = "Status", priority = "Medium" });
+        using HttpResponseMessage created = await Client.SendAsync(create);
+        Uri location = created.Headers.Location!;
+
+        using HttpResponseMessage detail1 = await Client.GetAsync(location);
+        string etag1 = detail1.Headers.ETag!.ToString();
+        using HttpRequestMessage start = new(HttpMethod.Patch, location);
+        start.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        start.Headers.IfMatch.ParseAdd(etag1);
+        start.Content = JsonContent.Create(new { status = "InProgress" });
+        using HttpResponseMessage started = await Client.SendAsync(start);
+        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
+        string etag2 = started.Headers.ETag!.ToString();
+
+        using HttpRequestMessage pending = new(HttpMethod.Patch, location);
+        pending.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        pending.Headers.IfMatch.ParseAdd(etag2);
+        pending.Content = JsonContent.Create(new { status = "Pending" });
+        using HttpResponseMessage pendingResponse = await Client.SendAsync(pending);
+        Assert.Equal(HttpStatusCode.OK, pendingResponse.StatusCode);
+    }
+
+    [Fact]
+    public async Task ConcurrentPatchRequestsProduceOneSuccessAndOneConflict()
+    {
+        await RegisterLoginAsync("update-race@example.com");
+        string antiforgery = await IssueAntiforgeryTokenAsync();
+        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/todos");
+        create.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        create.Content = JsonContent.Create(new { title = "Race", priority = "Medium" });
+        using HttpResponseMessage created = await Client.SendAsync(create);
+        Uri location = created.Headers.Location!;
+        using HttpResponseMessage detail = await Client.GetAsync(location);
+        string etag = detail.Headers.ETag!.ToString();
+
+        HttpRequestMessage One() 
+        {
+            var request = new HttpRequestMessage(HttpMethod.Patch, location);
+            request.Headers.Add("X-XSRF-TOKEN", antiforgery);
+            request.Headers.IfMatch.ParseAdd(etag);
+            request.Content = JsonContent.Create(new { title = "One" });
+            return request;
+        }
+        HttpRequestMessage Two()
+        {
+            var request = new HttpRequestMessage(HttpMethod.Patch, location);
+            request.Headers.Add("X-XSRF-TOKEN", antiforgery);
+            request.Headers.IfMatch.ParseAdd(etag);
+            request.Content = JsonContent.Create(new { title = "Two" });
+            return request;
+        }
+
+        using HttpRequestMessage a = One();
+        using HttpRequestMessage b = Two();
+        Task<HttpResponseMessage> aTask = Client.SendAsync(a);
+        Task<HttpResponseMessage> bTask = Client.SendAsync(b);
+        using HttpResponseMessage aResponse = await aTask;
+        using HttpResponseMessage bResponse = await bTask;
+        var statuses = new[] { aResponse.StatusCode, bResponse.StatusCode };
+        Assert.Contains(HttpStatusCode.OK, statuses);
+        Assert.Contains(HttpStatusCode.Conflict, statuses);
+    }
 }
diff --git a/tests/Unit/Domain/TodoItemTests.cs b/tests/Unit/Domain/TodoItemTests.cs
index 3bb5a00..9fd653d 100644
--- a/tests/Unit/Domain/TodoItemTests.cs
+++ b/tests/Unit/Domain/TodoItemTests.cs
@@ -104,13 +104,34 @@ public sealed class TodoItemTests
 
     [Fact]
     public void TitleOverTwoHundredCharactersIsRejected()
     {
         var result = TodoItem.Create(OwnerId, new string('x', 201), null, TodoPriority.Medium, null, Now);
 
         Assert.False(result.IsSuccess);
         Assert.Equal("todo_title_invalid", result.Error!.Code);
     }
 
+    [Fact]
+    public void InProgressCanExplicitlyMoveBackToPending()
+    {
+        var todo = CreateTodo();
+        Assert.True(todo.Start(Now));
+
+        Assert.Equal(TodoStatus.InProgress, todo.Status);
+        todo.UpdateStatusForPatch(TodoStatus.Pending, Now.AddMinutes(1));
+        Assert.Equal(TodoStatus.Pending, todo.Status);
+    }
+
+    [Fact]
+    public void PatchStatusDoesNotPermitCompletedTransition()
+    {
+        var todo = CreateTodo();
+        Assert.True(todo.Complete(OwnerId, Now));
+
+        Assert.Throws<InvalidOperationException>(() =>
+            todo.UpdateStatusForPatch(TodoStatus.Pending, Now.AddMinutes(1)));
+    }
+
     private static TodoItem CreateTodo() =>
         TodoItem.Create(OwnerId, "Valid title", null, TodoPriority.Medium, null, Now).Value!;
 }
