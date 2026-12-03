Task 6 staged-tree review package
Base tree: ef621c30de60686744e56bb72367535728c55290
Head tree: 44f64166e7ab60d120759cd7728dab9db9561604

 src/Api/Domain/Todos/TodoItem.cs                   |   2 +-
 .../Features/Todos/CompleteTodo/CompleteTodo.cs    |  75 +++++++++++++
 src/Api/Features/Todos/DeleteTodo/DeleteTodo.cs    |  65 +++++++++++
 src/Api/Features/Todos/ReopenTodo/ReopenTodo.cs    |  75 +++++++++++++
 src/Api/Features/Todos/RestoreTodo/RestoreTodo.cs  |  75 +++++++++++++
 src/Api/Program.cs                                 |   4 +
 .../Features/Todos/CompleteTodoTests.cs            |  77 +++++++++++++
 .../Features/Todos/DeleteRestoreTodoTests.cs       | 122 +++++++++++++++++++++
 .../Integration/Features/Todos/ReopenTodoTests.cs  |  80 ++++++++++++++
 tests/Integration/Features/Todos/TodoTestBase.cs   |  18 +++
 10 files changed, 592 insertions(+), 1 deletion(-)

Full diff:
diff --git a/src/Api/Domain/Todos/TodoItem.cs b/src/Api/Domain/Todos/TodoItem.cs
index 893912e..c601fa2 100644
--- a/src/Api/Domain/Todos/TodoItem.cs
+++ b/src/Api/Domain/Todos/TodoItem.cs
@@ -158,21 +158,21 @@ public sealed class TodoItem
         if (DeletedAt is not null) return false;
         DeletedAt = now;
         DeletedByUserId = userId;
         UpdatedAt = now;
         return true;
     }
 
     public bool Restore(DateTimeOffset now)
     {
         if (DeletedAt is null) return false;
-        if (now >= DeletedAt.Value.AddDays(30))
+        if (now > DeletedAt.Value.AddDays(30))
             throw new InvalidOperationException("retention_expired");
         DeletedAt = null;
         DeletedByUserId = null;
         UpdatedAt = now;
         return true;
     }
 
     private void EnsureEditable()
     {
         EnsureNotDeletedOrArchived();
diff --git a/src/Api/Features/Todos/CompleteTodo/CompleteTodo.cs b/src/Api/Features/Todos/CompleteTodo/CompleteTodo.cs
new file mode 100644
index 0000000..d4dbf3f
--- /dev/null
+++ b/src/Api/Features/Todos/CompleteTodo/CompleteTodo.cs
@@ -0,0 +1,75 @@
+using Api.Common.Http;
+using Api.Common.Results;
+using Api.Domain.Todos;
+using Api.Infrastructure.Persistence;
+using Api.Services;
+using Microsoft.AspNetCore.Antiforgery;
+using Microsoft.EntityFrameworkCore;
+
+namespace Api.Features.Todos.CompleteTodo;
+
+public static class CompleteTodo
+{
+    public sealed record Response(Guid Id, TodoStatus Status, DateTimeOffset? CompletedAt, Guid? CompletedByUserId, DateTimeOffset UpdatedAt, uint Version);
+
+    public sealed class Endpoint : IEndpoint
+    {
+        public void Map(IEndpointRouteBuilder app)
+        {
+            app.MapPost("/api/v1/todos/{id:guid}/complete", async (
+                Guid id,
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
+                Result<Response> result = await handler.Handle(id, http.RequestAborted);
+                if (!result.IsSuccess)
+                    return Results.Json(result.Error!.ToProblemDetails(http), statusCode: result.Error.Kind.ToStatusCode());
+                Response response = result.Value!;
+                http.Response.Headers.ETag = $@"W/""{response.Version}""";
+                return Results.Ok(response);
+            }).RequireAuthorization();
+        }
+    }
+
+    public sealed class Handler(AppDbContext db, ICurrentUser currentUser, ITodoAccess access, TimeProvider timeProvider)
+    {
+        public async Task<Result<Response>> Handle(Guid id, CancellationToken cancellationToken)
+        {
+            if (currentUser.UserId is not Guid userId)
+                return Result<Response>.Fail(new Error(ErrorKind.Unauthenticated, "unauthenticated", "Authentication is required."));
+
+            TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
+            if (todo is null || access.GetAccess(todo.OwnerUserId, userId) != AccessDecision.Allowed)
+                return Hidden();
+
+            try
+            {
+                bool changed = todo.Complete(userId, timeProvider.GetUtcNow());
+                if (changed) await db.SaveChangesAsync(cancellationToken);
+                return Ok(todo);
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
+        private static Result<Response> Ok(TodoItem todo) =>
+            Result<Response>.Ok(new Response(todo.Id, todo.Status, todo.CompletedAt, todo.CompletedByUserId, todo.UpdatedAt, todo.Version));
+
+        private static Result<Response> Hidden() =>
+            Result<Response>.Fail(new Error(ErrorKind.NotFound, "not_found", "The requested todo was not found."));
+    }
+}
diff --git a/src/Api/Features/Todos/DeleteTodo/DeleteTodo.cs b/src/Api/Features/Todos/DeleteTodo/DeleteTodo.cs
new file mode 100644
index 0000000..5d186c9
--- /dev/null
+++ b/src/Api/Features/Todos/DeleteTodo/DeleteTodo.cs
@@ -0,0 +1,65 @@
+using Api.Common.Http;
+using Api.Common.Results;
+using Api.Domain.Todos;
+using Api.Infrastructure.Persistence;
+using Api.Services;
+using Microsoft.AspNetCore.Antiforgery;
+using Microsoft.EntityFrameworkCore;
+
+namespace Api.Features.Todos.DeleteTodo;
+
+public static class DeleteTodo
+{
+    public sealed class Endpoint : IEndpoint
+    {
+        public void Map(IEndpointRouteBuilder app)
+        {
+            app.MapDelete("/api/v1/todos/{id:guid}", async (
+                Guid id,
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
+                Result<bool> result = await handler.Handle(id, http.RequestAborted);
+                if (!result.IsSuccess)
+                    return Results.Json(result.Error!.ToProblemDetails(http), statusCode: result.Error.Kind.ToStatusCode());
+                return Results.NoContent();
+            }).RequireAuthorization();
+        }
+    }
+
+    public sealed class Handler(AppDbContext db, ICurrentUser currentUser, ITodoAccess access, TimeProvider timeProvider)
+    {
+        public async Task<Result<bool>> Handle(Guid id, CancellationToken cancellationToken)
+        {
+            if (currentUser.UserId is not Guid userId)
+                return Result<bool>.Fail(new Error(ErrorKind.Unauthenticated, "unauthenticated", "Authentication is required."));
+
+            TodoItem? todo = await db.TodoItems.IgnoreQueryFilters()
+                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
+            if (todo is null || access.GetAccess(todo.OwnerUserId, userId) != AccessDecision.Allowed)
+                return Hidden();
+
+            try
+            {
+                bool changed = todo.SoftDelete(userId, timeProvider.GetUtcNow());
+                if (changed) await db.SaveChangesAsync(cancellationToken);
+                return Result<bool>.Ok(true);
+            }
+            catch (DbUpdateConcurrencyException)
+            {
+                return Result<bool>.Fail(new Error(ErrorKind.Conflict, "concurrency_conflict", "The todo has changed."));
+            }
+        }
+
+        private static Result<bool> Hidden() =>
+            Result<bool>.Fail(new Error(ErrorKind.NotFound, "not_found", "The requested todo was not found."));
+    }
+}
diff --git a/src/Api/Features/Todos/ReopenTodo/ReopenTodo.cs b/src/Api/Features/Todos/ReopenTodo/ReopenTodo.cs
new file mode 100644
index 0000000..835fd7f
--- /dev/null
+++ b/src/Api/Features/Todos/ReopenTodo/ReopenTodo.cs
@@ -0,0 +1,75 @@
+using Api.Common.Http;
+using Api.Common.Results;
+using Api.Domain.Todos;
+using Api.Infrastructure.Persistence;
+using Api.Services;
+using Microsoft.AspNetCore.Antiforgery;
+using Microsoft.EntityFrameworkCore;
+
+namespace Api.Features.Todos.ReopenTodo;
+
+public static class ReopenTodo
+{
+    public sealed record Response(Guid Id, TodoStatus Status, DateTimeOffset? CompletedAt, Guid? CompletedByUserId, DateTimeOffset UpdatedAt, uint Version);
+
+    public sealed class Endpoint : IEndpoint
+    {
+        public void Map(IEndpointRouteBuilder app)
+        {
+            app.MapPost("/api/v1/todos/{id:guid}/reopen", async (
+                Guid id,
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
+                Result<Response> result = await handler.Handle(id, http.RequestAborted);
+                if (!result.IsSuccess)
+                    return Results.Json(result.Error!.ToProblemDetails(http), statusCode: result.Error.Kind.ToStatusCode());
+                Response response = result.Value!;
+                http.Response.Headers.ETag = $@"W/""{response.Version}""";
+                return Results.Ok(response);
+            }).RequireAuthorization();
+        }
+    }
+
+    public sealed class Handler(AppDbContext db, ICurrentUser currentUser, ITodoAccess access, TimeProvider timeProvider)
+    {
+        public async Task<Result<Response>> Handle(Guid id, CancellationToken cancellationToken)
+        {
+            if (currentUser.UserId is not Guid userId)
+                return Result<Response>.Fail(new Error(ErrorKind.Unauthenticated, "unauthenticated", "Authentication is required."));
+
+            TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
+            if (todo is null || access.GetAccess(todo.OwnerUserId, userId) != AccessDecision.Allowed)
+                return Hidden();
+
+            try
+            {
+                bool changed = todo.Reopen(timeProvider.GetUtcNow());
+                if (changed) await db.SaveChangesAsync(cancellationToken);
+                return Ok(todo);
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
+        private static Result<Response> Ok(TodoItem todo) =>
+            Result<Response>.Ok(new Response(todo.Id, todo.Status, todo.CompletedAt, todo.CompletedByUserId, todo.UpdatedAt, todo.Version));
+
+        private static Result<Response> Hidden() =>
+            Result<Response>.Fail(new Error(ErrorKind.NotFound, "not_found", "The requested todo was not found."));
+    }
+}
diff --git a/src/Api/Features/Todos/RestoreTodo/RestoreTodo.cs b/src/Api/Features/Todos/RestoreTodo/RestoreTodo.cs
new file mode 100644
index 0000000..c251abc
--- /dev/null
+++ b/src/Api/Features/Todos/RestoreTodo/RestoreTodo.cs
@@ -0,0 +1,75 @@
+using Api.Common.Http;
+using Api.Common.Results;
+using Api.Domain.Todos;
+using Api.Infrastructure.Persistence;
+using Api.Services;
+using Microsoft.AspNetCore.Antiforgery;
+using Microsoft.EntityFrameworkCore;
+
+namespace Api.Features.Todos.RestoreTodo;
+
+public static class RestoreTodo
+{
+    public sealed record Response(Guid Id, TodoStatus Status, DateTimeOffset? DeletedAt, DateTimeOffset UpdatedAt, uint Version);
+
+    public sealed class Endpoint : IEndpoint
+    {
+        public void Map(IEndpointRouteBuilder app)
+        {
+            app.MapPost("/api/v1/todos/{id:guid}/restore", async (
+                Guid id,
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
+                Result<Response> result = await handler.Handle(id, http.RequestAborted);
+                if (!result.IsSuccess)
+                    return Results.Json(result.Error!.ToProblemDetails(http), statusCode: result.Error.Kind.ToStatusCode());
+                Response response = result.Value!;
+                http.Response.Headers.ETag = $@"W/""{response.Version}""";
+                return Results.Ok(response);
+            }).RequireAuthorization();
+        }
+    }
+
+    public sealed class Handler(AppDbContext db, ICurrentUser currentUser, ITodoAccess access, TimeProvider timeProvider)
+    {
+        public async Task<Result<Response>> Handle(Guid id, CancellationToken cancellationToken)
+        {
+            if (currentUser.UserId is not Guid userId)
+                return Result<Response>.Fail(new Error(ErrorKind.Unauthenticated, "unauthenticated", "Authentication is required."));
+
+            TodoItem? todo = await db.TodoItems.IgnoreQueryFilters()
+                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
+            if (todo is null || access.GetAccess(todo.OwnerUserId, userId) != AccessDecision.Allowed)
+                return Hidden();
+            if (todo.DeletedAt is null)
+                return Result<Response>.Fail(new Error(ErrorKind.Conflict, "restore_not_deleted", "The todo is not deleted."));
+
+            try
+            {
+                todo.Restore(timeProvider.GetUtcNow());
+                await db.SaveChangesAsync(cancellationToken);
+                return Result<Response>.Ok(new Response(todo.Id, todo.Status, todo.DeletedAt, todo.UpdatedAt, todo.Version));
+            }
+            catch (DbUpdateConcurrencyException)
+            {
+                return Result<Response>.Fail(new Error(ErrorKind.Conflict, "concurrency_conflict", "The todo has changed."));
+            }
+            catch (InvalidOperationException ex) when (ex.Message == "retention_expired")
+            {
+                return Result<Response>.Fail(new Error(ErrorKind.Gone, "retention_expired", "The todo retention period has expired."));
+            }
+        }
+
+        private static Result<Response> Hidden() =>
+            Result<Response>.Fail(new Error(ErrorKind.NotFound, "not_found", "The requested todo was not found."));
+    }
+}
diff --git a/src/Api/Program.cs b/src/Api/Program.cs
index bef53d4..929473a 100644
--- a/src/Api/Program.cs
+++ b/src/Api/Program.cs
@@ -44,20 +44,24 @@ builder.Services.AddScoped<IIdentityEmailSender, LoggingIdentityEmailSender>();
 builder.Services.AddScoped<RegisterUser.Handler>();
 builder.Services.AddScoped<ConfirmEmail.Handler>();
 builder.Services.AddScoped<Login.Handler>();
 builder.Services.AddScoped<RequestPasswordReset.Handler>();
 builder.Services.AddScoped<ResetPassword.Handler>();
 builder.Services.AddScoped<ChangePassword.Handler>();
 builder.Services.AddScoped<Api.Features.Todos.CreateTodo.CreateTodo.Handler>();
 builder.Services.AddScoped<Api.Features.Todos.GetTodos.GetTodos.Handler>();
 builder.Services.AddScoped<Api.Features.Todos.GetTodo.GetTodo.Handler>();
 builder.Services.AddScoped<Api.Features.Todos.UpdateTodo.UpdateTodo.Handler>();
+builder.Services.AddScoped<Api.Features.Todos.CompleteTodo.CompleteTodo.Handler>();
+builder.Services.AddScoped<Api.Features.Todos.ReopenTodo.ReopenTodo.Handler>();
+builder.Services.AddScoped<Api.Features.Todos.DeleteTodo.DeleteTodo.Handler>();
+builder.Services.AddScoped<Api.Features.Todos.RestoreTodo.RestoreTodo.Handler>();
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
diff --git a/tests/Integration/Features/Todos/CompleteTodoTests.cs b/tests/Integration/Features/Todos/CompleteTodoTests.cs
new file mode 100644
index 0000000..0b52558
--- /dev/null
+++ b/tests/Integration/Features/Todos/CompleteTodoTests.cs
@@ -0,0 +1,77 @@
+using System.Net;
+using System.Net.Http.Json;
+using Api.Domain.Todos;
+using Integration.Fixtures;
+using Xunit;
+
+namespace Integration.Features.Todos;
+
+[Collection("Postgres")]
+[Trait("Category", "TodoLifecycle")]
+public sealed class CompleteTodoTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
+{
+    [Fact]
+    public async Task CompleteIsIdempotentAndHidesAnotherUsersTodo()
+    {
+        Guid ownerId = await RegisterLoginAsync("complete-owner@example.com");
+        string token = await IssueAntiforgeryTokenAsync();
+        Uri location = await CreateTodoAsync(token, "Complete me");
+        Guid id = Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);
+
+        using HttpRequestMessage complete1 = Post(location.ToString().TrimEnd('/') + "/complete", token);
+        using HttpResponseMessage first = await Client.SendAsync(complete1);
+        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
+        var completed = await first.Content.ReadFromJsonAsync<TodoLifecycleResponse>();
+        Assert.Equal("Completed", completed!.Status);
+        Assert.Equal(ownerId, completed.CompletedByUserId);
+
+        using HttpRequestMessage complete2 = Post(location.ToString().TrimEnd('/') + "/complete", token);
+        using HttpResponseMessage second = await Client.SendAsync(complete2);
+        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
+        var repeated = await second.Content.ReadFromJsonAsync<TodoLifecycleResponse>();
+        Assert.Equal("Completed", repeated!.Status);
+
+        await using (var db = Fixture.CreateContext())
+        {
+            TodoItem? todo = await db.TodoItems.FindAsync(id);
+            Assert.NotNull(todo);
+            Assert.Equal(TodoStatus.Completed, todo.Status);
+        }
+
+        await RegisterLoginAsync("complete-other@example.com");
+        string otherToken = await IssueAntiforgeryTokenAsync();
+        using HttpRequestMessage hidden = Post(location.ToString().TrimEnd('/') + "/complete", otherToken);
+        using HttpResponseMessage hiddenResponse = await Client.SendAsync(hidden);
+        Assert.Equal(HttpStatusCode.NotFound, hiddenResponse.StatusCode);
+    }
+
+    [Fact]
+    public async Task CompleteRequiresAuthenticationAndAntiforgery()
+    {
+        await RegisterLoginAsync("complete-security@example.com");
+        string token = await IssueAntiforgeryTokenAsync();
+        Uri location = await CreateTodoAsync(token, "Security");
+
+        using HttpRequestMessage missing = new(HttpMethod.Post, location.ToString().TrimEnd('/') + "/complete");
+        using HttpResponseMessage missingResponse = await Client.SendAsync(missing);
+        Assert.Equal(HttpStatusCode.BadRequest, missingResponse.StatusCode);
+    }
+
+    private async Task<Uri> CreateTodoAsync(string token, string title)
+    {
+        using HttpRequestMessage request = Post("/api/v1/todos", token);
+        request.Content = JsonContent.Create(new { title, priority = "Low" });
+        using HttpResponseMessage response = await Client.SendAsync(request);
+        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
+        return response.Headers.Location!;
+    }
+
+    private HttpRequestMessage Post(string path, string token)
+    {
+        var request = new HttpRequestMessage(HttpMethod.Post, path);
+        request.Headers.Add("X-XSRF-TOKEN", token);
+        return request;
+    }
+
+    private sealed record TodoLifecycleResponse(string Status, Guid? CompletedByUserId);
+}
diff --git a/tests/Integration/Features/Todos/DeleteRestoreTodoTests.cs b/tests/Integration/Features/Todos/DeleteRestoreTodoTests.cs
new file mode 100644
index 0000000..0597b09
--- /dev/null
+++ b/tests/Integration/Features/Todos/DeleteRestoreTodoTests.cs
@@ -0,0 +1,122 @@
+using System.Net;
+using System.Net.Http.Json;
+using Api.Domain.Todos;
+using Integration.Fixtures;
+using Microsoft.EntityFrameworkCore;
+using Xunit;
+
+namespace Integration.Features.Todos;
+
+[Collection("Postgres")]
+[Trait("Category", "TodoLifecycle")]
+public sealed class DeleteRestoreTodoTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
+{
+    [Fact]
+    public async Task DeleteIsIdempotentAndRestoreAtBoundarySucceeds()
+    {
+        await RegisterLoginAsync("delete-boundary@example.com");
+        string token = await IssueAntiforgeryTokenAsync();
+        Uri location = await CreateTodoAsync(token);
+        Guid id = Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);
+
+        using HttpRequestMessage delete1 = new(HttpMethod.Delete, location);
+        delete1.Headers.Add("X-XSRF-TOKEN", token);
+        using HttpResponseMessage first = await Client.SendAsync(delete1);
+        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
+
+        using HttpRequestMessage delete2 = new(HttpMethod.Delete, location);
+        delete2.Headers.Add("X-XSRF-TOKEN", token);
+        using HttpResponseMessage second = await Client.SendAsync(delete2);
+        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);
+
+        await using (var db = Fixture.CreateContext())
+        {
+            TodoItem todo = await db.TodoItems.IgnoreQueryFilters().SingleAsync(x => x.Id == id);
+            Assert.NotNull(todo.DeletedAt);
+        }
+
+        Factory.TimeProvider.UtcNow = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
+        await LoginAsync("delete-boundary@example.com");
+        string boundaryToken = await IssueAntiforgeryTokenAsync();
+        using HttpRequestMessage restore = Post(location.ToString().TrimEnd('/') + "/restore", boundaryToken);
+        using HttpResponseMessage restored = await Client.SendAsync(restore);
+        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
+        var body = await restored.Content.ReadFromJsonAsync<Response>(TestContext.Current.CancellationToken);
+        Assert.Equal("Pending", body!.Status);
+
+        await using (var db = Fixture.CreateContext())
+        {
+            TodoItem todo = await db.TodoItems.SingleAsync(x => x.Id == id);
+            Assert.Null(todo.DeletedAt);
+        }
+    }
+
+    [Fact]
+    public async Task RestoreOneTickAfterThirtyDaysReturnsGone()
+    {
+        await RegisterLoginAsync("delete-expired@example.com");
+        string token = await IssueAntiforgeryTokenAsync();
+        Uri location = await CreateTodoAsync(token);
+
+        using HttpRequestMessage delete = new(HttpMethod.Delete, location);
+        delete.Headers.Add("X-XSRF-TOKEN", token);
+        using HttpResponseMessage deleted = await Client.SendAsync(delete, TestContext.Current.CancellationToken);
+        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
+
+        Factory.TimeProvider.UtcNow = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero).AddTicks(1);
+        await LoginAsync("delete-expired@example.com");
+        string expiredToken = await IssueAntiforgeryTokenAsync();
+        using HttpRequestMessage restore = Post(location.ToString().TrimEnd('/') + "/restore", expiredToken);
+        using HttpResponseMessage response = await Client.SendAsync(restore, TestContext.Current.CancellationToken);
+        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
+        var problem = await response.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
+        Assert.Equal("retention_expired", problem!.Code);
+        Assert.False(string.IsNullOrWhiteSpace(problem.CorrelationId));
+    }
+
+    [Fact]
+    public async Task RestoreWithoutDeleteReturnsConflictAndAnotherUserIsHidden()
+    {
+        await RegisterLoginAsync("restore-owner@example.com");
+        string token = await IssueAntiforgeryTokenAsync();
+        Uri location = await CreateTodoAsync(token);
+
+        using HttpResponseMessage conflict = await Client.SendAsync(Post(location.ToString().TrimEnd('/') + "/restore", token), TestContext.Current.CancellationToken);
+        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
+
+        await RegisterLoginAsync("restore-other@example.com");
+        string otherToken = await IssueAntiforgeryTokenAsync();
+        using HttpResponseMessage hidden = await Client.SendAsync(Post(location.ToString().TrimEnd('/') + "/restore", otherToken), TestContext.Current.CancellationToken);
+        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
+    }
+
+    [Fact]
+    public async Task DeleteRequiresAntiforgery()
+    {
+        await RegisterLoginAsync("delete-csrf@example.com");
+        string token = await IssueAntiforgeryTokenAsync();
+        Uri location = await CreateTodoAsync(token);
+        using HttpRequestMessage missing = new(HttpMethod.Delete, location);
+        using HttpResponseMessage response = await Client.SendAsync(missing, TestContext.Current.CancellationToken);
+        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
+    }
+
+    private async Task<Uri> CreateTodoAsync(string token)
+    {
+        using HttpRequestMessage request = Post("/api/v1/todos", token);
+        request.Content = JsonContent.Create(new { title = "Delete me", priority = "Low" });
+        using HttpResponseMessage response = await Client.SendAsync(request);
+        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
+        return response.Headers.Location!;
+    }
+
+    private HttpRequestMessage Post(string path, string token)
+    {
+        var request = new HttpRequestMessage(HttpMethod.Post, path);
+        request.Headers.Add("X-XSRF-TOKEN", token);
+        return request;
+    }
+
+    private sealed record Response(string Status);
+    private sealed record Problem(string Code, string CorrelationId);
+}
diff --git a/tests/Integration/Features/Todos/ReopenTodoTests.cs b/tests/Integration/Features/Todos/ReopenTodoTests.cs
new file mode 100644
index 0000000..de0af28
--- /dev/null
+++ b/tests/Integration/Features/Todos/ReopenTodoTests.cs
@@ -0,0 +1,80 @@
+using System.Net;
+using System.Net.Http.Json;
+using Api.Domain.Todos;
+using Integration.Fixtures;
+using Xunit;
+
+namespace Integration.Features.Todos;
+
+[Collection("Postgres")]
+[Trait("Category", "TodoLifecycle")]
+public sealed class ReopenTodoTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
+{
+    [Fact]
+    public async Task ReopenChangesCompletedToPendingAndIsIdempotent()
+    {
+        await RegisterLoginAsync("reopen-owner@example.com");
+        string token = await IssueAntiforgeryTokenAsync();
+        Uri location = await CreateTodoAsync(token);
+
+        string basePath = location.ToString().TrimEnd('/');
+        using HttpResponseMessage completed = await Client.SendAsync(Post(basePath + "/complete", token));
+        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
+
+        using HttpResponseMessage reopened = await Client.SendAsync(Post(basePath + "/reopen", token));
+        Assert.Equal(HttpStatusCode.OK, reopened.StatusCode);
+        var response = await reopened.Content.ReadFromJsonAsync<Response>();
+        Assert.Equal("Pending", response!.Status);
+        Assert.Null(response.CompletedAt);
+
+        using HttpResponseMessage repeated = await Client.SendAsync(Post(basePath + "/reopen", token));
+        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
+        var repeatedResponse = await repeated.Content.ReadFromJsonAsync<Response>();
+        Assert.Equal("Pending", repeatedResponse!.Status);
+    }
+
+    [Fact]
+    public async Task ReopenPendingIsSuccessfulAndCrossUserAccessIsHidden()
+    {
+        await RegisterLoginAsync("reopen-pending@example.com");
+        string token = await IssueAntiforgeryTokenAsync();
+        Uri location = await CreateTodoAsync(token);
+
+        using HttpResponseMessage pending = await Client.SendAsync(Post(location.ToString().TrimEnd('/') + "/reopen", token));
+        Assert.Equal(HttpStatusCode.OK, pending.StatusCode);
+
+        await RegisterLoginAsync("reopen-other@example.com");
+        string otherToken = await IssueAntiforgeryTokenAsync();
+        using HttpResponseMessage hidden = await Client.SendAsync(Post(location.ToString().TrimEnd('/') + "/reopen", otherToken));
+        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
+    }
+
+    [Fact]
+    public async Task ReopenRequiresAntiforgery()
+    {
+        await RegisterLoginAsync("reopen-csrf@example.com");
+        string token = await IssueAntiforgeryTokenAsync();
+        Uri location = await CreateTodoAsync(token);
+        using HttpRequestMessage missing = new(HttpMethod.Post, location.ToString().TrimEnd('/') + "/reopen");
+        using HttpResponseMessage response = await Client.SendAsync(missing);
+        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
+    }
+
+    private async Task<Uri> CreateTodoAsync(string token)
+    {
+        using HttpRequestMessage request = Post("/api/v1/todos", token);
+        request.Content = JsonContent.Create(new { title = "Reopen me", priority = "Medium" });
+        using HttpResponseMessage response = await Client.SendAsync(request);
+        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
+        return response.Headers.Location!;
+    }
+
+    private HttpRequestMessage Post(string path, string token)
+    {
+        var request = new HttpRequestMessage(HttpMethod.Post, path);
+        request.Headers.Add("X-XSRF-TOKEN", token);
+        return request;
+    }
+
+    private sealed record Response(string Status, DateTimeOffset? CompletedAt);
+}
diff --git a/tests/Integration/Features/Todos/TodoTestBase.cs b/tests/Integration/Features/Todos/TodoTestBase.cs
index 0cb4267..73bf682 100644
--- a/tests/Integration/Features/Todos/TodoTestBase.cs
+++ b/tests/Integration/Features/Todos/TodoTestBase.cs
@@ -62,40 +62,58 @@ public abstract class TodoTestBase : IAsyncLifetime
 
     protected async Task<string> IssueAntiforgeryTokenAsync()
     {
         using HttpResponseMessage response = await Client.GetAsync("/api/v1/auth/antiforgery");
         Assert.Equal(HttpStatusCode.OK, response.StatusCode);
         var body = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
         Assert.False(string.IsNullOrWhiteSpace(body?.Token));
         return body!.Token;
     }
 
+    protected async Task LoginAsync(string email)
+    {
+        using HttpResponseMessage login = await Client.PostAsJsonAsync("/api/v1/auth/login",
+            new { email, password = "Strong Password 123", persistent = false });
+        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
+    }
+
     protected sealed record RegisterResponse(Guid UserId);
     protected sealed record AntiforgeryResponse(string Token);
 
     protected sealed class TodoApiFactory(string connectionString) : WebApplicationFactory<Program>
     {
         public CapturingIdentityEmailSender EmailSender { get; } = new();
 
         protected override void ConfigureWebHost(IWebHostBuilder builder)
         {
             builder.UseEnvironment("Testing");
             builder.ConfigureAppConfiguration((_, config) =>
                 config.AddInMemoryCollection(new Dictionary<string, string?>
                 {
                     ["ConnectionStrings:todo-db"] = connectionString
                 }));
             builder.ConfigureTestServices(services =>
             {
                 services.AddSingleton<IIdentityEmailSender>(EmailSender);
+                services.AddSingleton<TimeProvider>(TimeProvider);
             });
         }
+
+        public MutableTimeProvider TimeProvider { get; } =
+            new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
+    }
+
+    public sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
+    {
+        public DateTimeOffset UtcNow { get; set; } = start;
+
+        public override DateTimeOffset GetUtcNow() => UtcNow;
     }
 
     public sealed class CapturingIdentityEmailSender : IIdentityEmailSender
     {
         private readonly Dictionary<string, string> _confirmation = new(StringComparer.OrdinalIgnoreCase);
 
         public Task SendConfirmationAsync(string email, string token, CancellationToken cancellationToken = default)
         {
             _confirmation[email] = token;
             return Task.CompletedTask;
