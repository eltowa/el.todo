Task 5 fix round 2 staged-tree review package
Fix base tree: 39d97ca7566bbb2c0589a364a71d356bfd04b23d
Head tree: ef621c30de60686744e56bb72367535728c55290
No commits were created.

--- Diff stat ---
 .../plans/2026-12-01-identity-personal-todos.md    |  2 +-
 src/Api/Features/Todos/UpdateTodo/UpdateTodo.cs    |  2 +
 tests/Integration/Features/Todos/TodoTestBase.cs   | 12 +++-
 .../Integration/Features/Todos/UpdateTodoTests.cs  | 73 ++++++++++++++++++++++
 4 files changed, 85 insertions(+), 4 deletions(-)

--- Full diff ---
diff --git a/docs/superpowers/plans/2026-12-01-identity-personal-todos.md b/docs/superpowers/plans/2026-12-01-identity-personal-todos.md
index 6577ff7..5528a81 100644
--- a/docs/superpowers/plans/2026-12-01-identity-personal-todos.md
+++ b/docs/superpowers/plans/2026-12-01-identity-personal-todos.md
@@ -231,21 +231,21 @@ Cover create/list/detail/update, title length 1–200, description length 0–10
 - [ ] **Step 2: Implement `ITodoAccess` personal visibility rules.**
 
 Owner-only access for personal todo scope: hidden resources return 404 before forbidden checks.
 
 - [ ] **Step 3: Implement CreateTodo and GetTodos.**
 
 Create uses the current user, 201 response and Location; list uses projected queries, filters, deterministic sort and `pageSize ≤ 100`.
 
 - [ ] **Step 4: Implement GetTodo and UpdateTodo.**
 
-Detail returns ETag; update requires `If-Match`, applies merge-patch semantics and returns the updated ETag.
+Detail returns ETag; update requires `If-Match`, applies merge-patch semantics and returns the updated ETag. PATCH status may move only between `Pending` and `InProgress`; requesting `Completed` returns 400 `use_complete_endpoint`, while status changes from an already-completed todo return 409 `invalid_state_transition`. Use the dedicated reopen endpoint to leave `Completed`.
 
 - [ ] **Step 5: Verify todo CRUD integration tests.**
 
 Run `dotnet test tests/Integration/Integration.csproj --filter Todos`.
 Expected: create, list, detail and update tests pass.
 
 ### Task 6: Implement todo completion, reopen, delete and restore
 
 **Files:**
 - Create: `src/Api/Features/Todos/CompleteTodo/CompleteTodo.cs`
diff --git a/src/Api/Features/Todos/UpdateTodo/UpdateTodo.cs b/src/Api/Features/Todos/UpdateTodo/UpdateTodo.cs
index f7d4997..ec3e41f 100644
--- a/src/Api/Features/Todos/UpdateTodo/UpdateTodo.cs
+++ b/src/Api/Features/Todos/UpdateTodo/UpdateTodo.cs
@@ -140,20 +140,22 @@ public static class UpdateTodo
                         return Result<Response>.Fail(new Error(ErrorKind.Validation, "invalid_priority", "Priority is invalid."));
                     todo.UpdatePriority(priority, now);
                 }
                 if (request.StatusSet && request.Status.HasValue)
                 {
                     JsonElement statusElement = request.Status.Value;
                     if (statusElement.ValueKind != JsonValueKind.String
                         || !Enum.TryParse<TodoStatus>(statusElement.GetString(), true, out TodoStatus status)
                         || !Enum.IsDefined(status))
                         return Result<Response>.Fail(new Error(ErrorKind.Validation, "invalid_status", "Status is invalid."));
+                    if (status == TodoStatus.Completed)
+                        return Result<Response>.Fail(new Error(ErrorKind.Validation, "use_complete_endpoint", "Use the dedicated complete endpoint."));
                     todo.UpdateStatusForPatch(status, now);
                 }
                 if (request.DueAtSet) todo.UpdateDueAt(request.DueAt, now);
 
                 await db.SaveChangesAsync(cancellationToken);
                 return Result<Response>.Ok(new Response(
                     todo.Id, todo.Title, todo.Description, todo.Priority, todo.Status,
                     todo.DueAt, todo.UpdatedAt, todo.Version));
             }
             catch (DbUpdateConcurrencyException)
diff --git a/tests/Integration/Features/Todos/TodoTestBase.cs b/tests/Integration/Features/Todos/TodoTestBase.cs
index de7c0ad..0cb4267 100644
--- a/tests/Integration/Features/Todos/TodoTestBase.cs
+++ b/tests/Integration/Features/Todos/TodoTestBase.cs
@@ -5,29 +5,35 @@ using Api.Services.Identity;
 using Integration.Fixtures;
 using Microsoft.AspNetCore.Hosting;
 using Microsoft.AspNetCore.Mvc.Testing;
 using Microsoft.AspNetCore.TestHost;
 using Microsoft.Extensions.Configuration;
 using Microsoft.Extensions.DependencyInjection;
 using Xunit;
 
 namespace Integration.Features.Todos;
 
-public abstract class TodoTestBase(PostgresApiFixture fixture) : IAsyncLifetime
+public abstract class TodoTestBase : IAsyncLifetime
 {
+    protected PostgresApiFixture Fixture { get; }
     protected TodoApiFactory Factory { get; private set; } = null!;
     protected HttpClient Client { get; private set; } = null!;
 
+    protected TodoTestBase(PostgresApiFixture fixture)
+    {
+        Fixture = fixture;
+    }
+
     public async ValueTask InitializeAsync()
     {
-        await fixture.ResetAsync(TestContext.Current.CancellationToken);
-        Factory = new TodoApiFactory(fixture.ConnectionString);
+        await Fixture.ResetAsync(TestContext.Current.CancellationToken);
+        Factory = new TodoApiFactory(Fixture.ConnectionString);
         Client = Factory.CreateClient(new WebApplicationFactoryClientOptions
         {
             BaseAddress = new Uri("https://localhost"),
             HandleCookies = true,
             AllowAutoRedirect = true
         });
     }
 
     public async ValueTask DisposeAsync()
     {
diff --git a/tests/Integration/Features/Todos/UpdateTodoTests.cs b/tests/Integration/Features/Todos/UpdateTodoTests.cs
index 2d443cf..d3c1fcd 100644
--- a/tests/Integration/Features/Todos/UpdateTodoTests.cs
+++ b/tests/Integration/Features/Todos/UpdateTodoTests.cs
@@ -1,14 +1,16 @@
 using System.Net;
 using System.Net.Http.Json;
 using System.Text;
+using Api.Domain.Todos;
 using Integration.Fixtures;
+using Microsoft.EntityFrameworkCore;
 using Xunit;
 
 namespace Integration.Features.Todos;
 
 [Collection("Postgres")]
 public sealed class UpdateTodoTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
 {
     [Fact]
     public async Task UpdateRequiresIfMatchAndRejectsStaleETagAndInvalidLengths()
     {
@@ -223,11 +225,82 @@ public sealed class UpdateTodoTests(PostgresApiFixture fixture) : TodoTestBase(f
         using HttpRequestMessage a = One();
         using HttpRequestMessage b = Two();
         Task<HttpResponseMessage> aTask = Client.SendAsync(a);
         Task<HttpResponseMessage> bTask = Client.SendAsync(b);
         using HttpResponseMessage aResponse = await aTask;
         using HttpResponseMessage bResponse = await bTask;
         var statuses = new[] { aResponse.StatusCode, bResponse.StatusCode };
         Assert.Contains(HttpStatusCode.OK, statuses);
         Assert.Contains(HttpStatusCode.Conflict, statuses);
     }
+
+    [Theory]
+    [InlineData("Pending")]
+    [InlineData("InProgress")]
+    public async Task PatchRequestingCompletedFromEditableStatusIsBadRequest(string startStatus)
+    {
+        await RegisterLoginAsync($"update-complete-{startStatus}@example.com");
+        string antiforgery = await IssueAntiforgeryTokenAsync();
+        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/todos");
+        create.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        create.Content = JsonContent.Create(new { title = "Completion boundary", priority = "Medium" });
+        using HttpResponseMessage created = await Client.SendAsync(create);
+        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
+        Uri location = created.Headers.Location!;
+
+        using HttpResponseMessage detail = await Client.GetAsync(location);
+        string etag = detail.Headers.ETag!.ToString();
+        using HttpRequestMessage request = new(HttpMethod.Patch, location);
+        request.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        request.Headers.IfMatch.ParseAdd(etag);
+        request.Content = JsonContent.Create(new { status = startStatus });
+        using HttpResponseMessage startResponse = await Client.SendAsync(request);
+        Assert.Equal(HttpStatusCode.OK, startResponse.StatusCode);
+        string startEtag = startResponse.Headers.ETag!.ToString();
+
+        using HttpRequestMessage completed = new(HttpMethod.Patch, location);
+        completed.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        completed.Headers.IfMatch.ParseAdd(startEtag);
+        completed.Content = JsonContent.Create(new { status = "Completed" });
+        using HttpResponseMessage completedResponse = await Client.SendAsync(completed);
+        Assert.Equal(HttpStatusCode.BadRequest, completedResponse.StatusCode);
+        var problem = await completedResponse.Content.ReadFromJsonAsync<ProblemResponse>();
+        Assert.Equal("use_complete_endpoint", problem!.Code);
+    }
+
+    [Theory]
+    [InlineData("Pending")]
+    [InlineData("InProgress")]
+    public async Task PatchFromCompletedTodoToAnotherStatusIsConflict(string targetStatus)
+    {
+        Guid userId = await RegisterLoginAsync($"update-completed-{targetStatus}@example.com");
+        string antiforgery = await IssueAntiforgeryTokenAsync();
+        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/todos");
+        create.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        create.Content = JsonContent.Create(new { title = "Already complete", priority = "Medium" });
+        using HttpResponseMessage created = await Client.SendAsync(create);
+        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
+        Uri location = created!.Headers.Location!;
+        Guid todoId = Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);
+
+        await using (var db = Fixture.CreateContext())
+        {
+            TodoItem? todo = await db.TodoItems.SingleAsync(x => x.Id == todoId);
+            Assert.True(todo.Complete(userId, new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero)));
+            await db.SaveChangesAsync();
+        }
+
+        using HttpResponseMessage detail = await Client.GetAsync(location);
+        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
+        string etag = detail.Headers.ETag!.ToString();
+        using HttpRequestMessage request = new(HttpMethod.Patch, location);
+        request.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        request.Headers.IfMatch.ParseAdd(etag);
+        request.Content = JsonContent.Create(new { status = targetStatus });
+        using HttpResponseMessage response = await Client.SendAsync(request);
+        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
+        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
+        Assert.Equal("invalid_state_transition", problem!.Code);
+    }
+
+    private sealed record ProblemResponse(string Code);
 }
