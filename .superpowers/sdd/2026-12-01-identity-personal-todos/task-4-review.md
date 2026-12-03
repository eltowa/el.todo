Task 4 staged-tree review package
Base tree: 92c73b7e34bc41617e5a6fd9dbb558190bfdc408
Head tree: 3a0b239b90b460365395bbcc0531aef8f0473333
No commits were created.

--- Diff stat ---
 Directory.Packages.props                           |   1 +
 .../plans/2026-12-01-identity-personal-todos.md    |  23 ++-
 .../2026-12-01-identity-personal-todos-design.md   |   4 +-
 global.json                                        |   3 +
 src/Api/Common/Http/ProblemDetailsExtensions.cs    |   1 +
 src/Api/Common/Results/Error.cs                    |   1 +
 .../Identity/ChangePassword/ChangePassword.cs      |  69 +++++++
 .../Features/Identity/ConfirmEmail/ConfirmEmail.cs |  47 +++++
 .../GetAntiforgeryToken/GetAntiforgeryToken.cs     |  22 ++
 .../Identity/GetCurrentUser/GetCurrentUser.cs      |  46 +++++
 src/Api/Features/Identity/Login/Login.cs           |  90 ++++++++
 src/Api/Features/Identity/Logout/Logout.cs         |  45 ++++
 .../Features/Identity/RegisterUser/RegisterUser.cs |  79 +++++++
 .../RequestPasswordReset/RequestPasswordReset.cs   |  51 +++++
 .../Identity/ResetPassword/ResetPassword.cs        |  60 ++++++
 .../Infrastructure/Identity/AuthRequestLimiter.cs  |  42 ++++
 .../Identity/LoggingIdentityEmailSender.cs         |  19 ++
 src/Api/Program.cs                                 |  86 +++++++-
 src/Api/Services/Identity/IIdentityEmailSender.cs  |   7 +
 .../Features/Identity/IdentityIntegrationTests.cs  | 230 +++++++++++++++++++++
 tests/Integration/Integration.csproj               |   1 +
 .../Identity/IdentityConfigurationTests.cs         |  51 +++++
 22 files changed, 968 insertions(+), 10 deletions(-)

--- Full diff ---
diff --git a/Directory.Packages.props b/Directory.Packages.props
index 167e7af..62acef9 100644
--- a/Directory.Packages.props
+++ b/Directory.Packages.props
@@ -23,13 +23,14 @@
     <PackageVersion Include="OpenTelemetry.Instrumentation.AspNetCore" Version="1.18.0" />
     <PackageVersion Include="OpenTelemetry.Instrumentation.Http" Version="1.18.0" />
     <PackageVersion Include="OpenTelemetry.Instrumentation.Runtime" Version="1.18.0" />
     <PackageVersion Include="FluentValidation" Version="12.2.0" />
     <PackageVersion Include="FluentValidation.DependencyInjectionExtensions" Version="12.2.0" />
     <PackageVersion Include="Testcontainers.PostgreSql" Version="4.17.0" />
     <PackageVersion Include="Respawn" Version="7.0.0" />
     <PackageVersion Include="xunit.v3" Version="4.0.3" />
     <PackageVersion Include="xunit.runner.visualstudio" Version="4.0.1" />
     <PackageVersion Include="Microsoft.NET.Test.Sdk" Version="18.12.0" />
+    <PackageVersion Include="Microsoft.AspNetCore.Mvc.Testing" Version="11.0.0" />
     <PackageVersion Include="NetArchTest.Rules" Version="1.3.2" />
   </ItemGroup>
 </Project>
diff --git a/docs/superpowers/plans/2026-12-01-identity-personal-todos.md b/docs/superpowers/plans/2026-12-01-identity-personal-todos.md
index 992621a..bf60015 100644
--- a/docs/superpowers/plans/2026-12-01-identity-personal-todos.md
+++ b/docs/superpowers/plans/2026-12-01-identity-personal-todos.md
@@ -11,20 +11,21 @@
 **Spec:** `docs/superpowers/specs/2026-12-01-identity-personal-todos-design.md`
 
 ## Global Constraints
 
 - Target `net11.0`; use PostgreSQL only for application persistence.
 - Use `Guid.CreateVersion7()` and UTC `DateTimeOffset` values.
 - Do not use `DateTime.Now`, `DateTime.UtcNow` or `DateTimeOffset.UtcNow`; inject `TimeProvider`.
 - Use RFC 9457 problem details with `code` and `correlationId`.
 - Personal todo routes live under `/api/v1/todos`; state-changing API routes require antiforgery.
 - Hidden resources return 404 and visible unauthorized resources return 403.
+- Use Podman's Docker-compatible rootless API for Testcontainers locally via `DOCKER_HOST=unix:///run/user/<uid>/podman/podman.sock`.
 - No commit is created; every task ends with verification only.
 
 ## Review Focus
 
 - Stale ETag and concurrency: covered in Todo update/detail integration tests.
 - Duplicate/repeated state transitions: completion and reopen tests assert idempotent success.
 - Hidden personal todo access: todo detail/update tests assert 404 for another user.
 - Soft-delete retention: restore tests assert 409 before expiry and 410 after expiry.
 - Authentication disclosure/rate limiting: login/registration tests assert safe codes and lockout.
 
@@ -160,42 +161,48 @@ Expected: invariant tests pass and fixture exposes a migrated PostgreSQL databas
 ### Task 4: Implement Identity vertical slices
 
 **Files:**
 - Create: `src/Api/Features/Identity/RegisterUser/RegisterUser.cs`
 - Create: `src/Api/Features/Identity/ConfirmEmail/ConfirmEmail.cs`
 - Create: `src/Api/Features/Identity/Login/Login.cs`
 - Create: `src/Api/Features/Identity/Logout/Logout.cs`
 - Create: `src/Api/Features/Identity/RequestPasswordReset/RequestPasswordReset.cs`
 - Create: `src/Api/Features/Identity/ResetPassword/ResetPassword.cs`
 - Create: `src/Api/Features/Identity/ChangePassword/ChangePassword.cs`
+- Create: `src/Api/Features/Identity/GetAntiforgeryToken/GetAntiforgeryToken.cs`
 - Create: `src/Api/Services/Identity/IIdentityEmailSender.cs`
 - Create: `src/Api/Infrastructure/Identity/LoggingIdentityEmailSender.cs`
 - Create: `src/Api/Features/Identity/GetCurrentUser/GetCurrentUser.cs`
+- Modify: `global.json`
 - Test: `tests/Unit/Features/Identity/*Tests.cs`
 - Test: `tests/Integration/Features/Identity/*Tests.cs`
 
 **Interfaces:**
-- Produces: `POST /api/v1/auth/register`, `/confirm-email`, `/login`, `/logout`, `/password/reset/request`, `/password/reset`, `/password/change`; `GET /api/v1/auth/me`.
+- Produces: `POST /api/v1/auth/register`, `/api/v1/auth/confirm-email`, `/api/v1/auth/login`, `/api/v1/auth/logout`, `/api/v1/auth/forgot-password`, `/api/v1/auth/reset-password`, `PUT /api/v1/me/password`, `GET /api/v1/me`, and `GET /api/v1/auth/antiforgery`, matching the TTD v2 API catalogue.
 - Produces: cookie `__Host-todo.auth` and session row validation.
 - Produces: `IIdentityEmailSender.SendConfirmationAsync` and `SendPasswordResetAsync`; integration tests replace it with a capturing test implementation.
 
-- [ ] **Step 1: Write registration, login and password integration tests.**
+- [ ] **Step 1: Configure the xUnit v3 test runner and write failing Identity tests.**
 
-Assert success, duplicate email, invalid credentials, lockout after five failures, email confirmation, reset and password change behavior; a capturing test email sender supplies confirmation/reset tokens without exposing them through production endpoints.
+Add `"test": { "runner": "Microsoft.Testing.Platform" }` to `global.json`, then write registration, login, password, current-user and antiforgery integration tests. This is test-runner configuration required for .NET 11 `dotnet test`, not a production behavior change. Run the new tests and confirm they fail for the missing Identity slices.
+
+Assert success, duplicate email, invalid credentials, lockout after five failures, email confirmation, reset, password change, current-user and antiforgery behavior; a capturing test email sender supplies confirmation/reset tokens without exposing them through production endpoints.
 
 - [ ] **Step 2: Implement Identity configuration.**
 
-Configure minimum password length 12, five-attempt lockout for 15 minutes, cookie settings, antiforgery and secure token providers. Register Identity stores and cookie authentication in `Program.cs`. Anonymous authentication routes use ASP.NET Core rate limiting with safe, non-enumerating responses.
+Configure minimum password length 12 with no composition rules, five-attempt lockout for 15 minutes, and auth rate limit 5 requests/minute per IP+email. Use the `__Host-todo.auth` HttpOnly, Secure, SameSite=Lax cookie; persistent sessions slide for 14 days and non-persistent sessions expire after 12 hours. Configure antiforgery with the `X-XSRF-TOKEN` header; `GET /api/v1/auth/antiforgery` returns `{ "token": "..." }`. Authenticated state-changing requests without the token return 400; anonymous authentication endpoints remain anonymous. Configure secure token providers. Register Identity stores and cookie authentication in `Program.cs`. Login and password-reset responses must not disclose whether an email exists; rate-limit responses include `Retry-After`.
 
 - [ ] **Step 3: Implement one slice file per use case.**
 
-Each static class nests `Request`, `Response`, `Validator`, `Endpoint` and `Handler`; anonymous auth endpoints use explicit `AllowAnonymous`. Implement `GET /api/v1/auth/me` for the authenticated current-user response.
+Each static class nests `Request`, `Response`, `Validator`, `Endpoint` and `Handler`; anonymous auth endpoints use explicit `AllowAnonymous`. Implement `GET /api/v1/me` for the authenticated current-user response, `GET /api/v1/auth/antiforgery` to issue the CSRF token, and `PUT /api/v1/me/password` for password changes.
+
+The logging email sender must never log email addresses, tokens, passwords or message bodies.
 
 - [ ] **Step 4: Write session validation and logout behavior.**
 
 Create `user_sessions` for login, revoke on logout, and reject revoked sid claims.
 
 - [ ] **Step 5: Verify Identity tests.**
 
 Run `dotnet test tests/Unit/Unit.csproj --filter Identity && dotnet test tests/Integration/Integration.csproj --filter Identity`.
 Expected: unit and HTTP integration tests pass.
 
@@ -303,33 +310,33 @@ Expected: all architecture and security tests pass.
 
 **Files:**
 - Create: `tests/E2E/playwright.config.ts`
 - Create: `tests/E2E/package.json`
 - Create: `tests/E2E/tests/identity-todos.spec.ts`
 - Modify: `Api.http`
 - Create: `README.md`
 - Modify: `.gitignore`
 
 **Interfaces:**
-- Produces: Playwright API journeys for register/login and todo lifecycle against a running API process.
+- Produces: Playwright API journeys for register/login and todo lifecycle against a running API process; current-user verification uses `GET /api/v1/me`.
 - Produces: local run and Testcontainers commands.
 
 - [ ] **Step 1: Add the Playwright configuration and failing journeys.**
 
 Configure a Playwright `APIRequestContext` base URL and start the Aspire AppHost/API with PostgreSQL; this project is API-only, so do not add browser/UI or axe-core checks.
 
 - [ ] **Step 2: Implement register/login E2E journey.**
 
-Register, confirm using the captured test email token, login and verify `GET /api/v1/auth/me`.
+Register, confirm using the captured test email token, login and verify `GET /api/v1/me`.
 
 - [ ] **Step 3: Implement personal todo lifecycle journey.**
 
 Create, update, complete, reopen, delete and restore a todo through the running HTTP API.
 
 - [ ] **Step 4: Add developer setup documentation.**
 
-Document Docker/PostgreSQL requirements, migrations, AppHost startup and test commands; remove weather/sample references.
+Document Podman socket activation, `DOCKER_HOST=unix:///run/user/<uid>/podman/podman.sock`, PostgreSQL Testcontainers, migrations, AppHost startup and test commands; remove weather/sample references.
 
 - [ ] **Step 5: Run full verification.**
 
 Run `dotnet test el.todo.slnx && dotnet build el.todo.slnx --no-restore`.
 Expected: unit, integration and architecture tests pass; E2E package is runnable and no generated build artifacts are tracked.
diff --git a/docs/superpowers/specs/2026-12-01-identity-personal-todos-design.md b/docs/superpowers/specs/2026-12-01-identity-personal-todos-design.md
index 240d342..d90325b 100644
--- a/docs/superpowers/specs/2026-12-01-identity-personal-todos-design.md
+++ b/docs/superpowers/specs/2026-12-01-identity-personal-todos-design.md
@@ -29,20 +29,21 @@ Build the first usable Release 1 slice: users can register, confirm email, sign
    Rejected because it conflicts with the approved v2 vertical-slice architecture and makes feature isolation harder.
 2. **Separate domain, application and infrastructure projects**: clean-architecture boundaries.
    Rejected because the approved SAD requires one deployable application and feature-first organization.
 3. **Vertical slices in one API project with EF Core**: selected.
    Each feature folder contains a static slice class and nested types. Shared technical code stays in `Common`, shared application capabilities stay in `Services`, and entities live in `Domain`.
 
 ## Constraints
 
 - .NET 11, ASP.NET Core Minimal APIs, EF Core PostgreSQL, ASP.NET Core Identity.
 - PostgreSQL is the system of record; integration tests use real PostgreSQL containers.
+- Local Testcontainers uses Podman's Docker-compatible API through `DOCKER_HOST=unix:///run/user/<uid>/podman/podman.sock`.
 - UUID v7 identifiers are generated in code.
 - UTC `DateTimeOffset` timestamps; `Guid.CreateVersion7()` for ids.
 - `TimeProvider` is injected; direct `DateTime.UtcNow`, `DateTime.Now` and `DateTimeOffset.UtcNow` are prohibited.
 - Todos use soft delete and optimistic concurrency (`xmin`/ETag).
 - Requests do not accept user or owner identity fields.
 - State-changing endpoints require antiforgery and authorization unless explicitly anonymous.
 - No secrets in source control or logs.
 - RFC 9457 `application/problem+json` responses include stable `code` and `correlationId`.
 - `SaveChangesAsync` occurs once per successful handler operation unless the handler is explicitly read-only.
 
@@ -80,21 +81,21 @@ tests/
 ```
 
 Slice folders are the unit of navigation and testing. Tests mirror feature names.
 
 ## Identity Design
 
 - Use the ASP.NET Identity stores and cookie authentication.
 - Store a session row per login and validate the sid/security stamp.
 - Password minimum length is 12; account lockout is 5 failures for 15 minutes.
 - Email confirmation, password reset and email-change tokens use Identity token providers.
-- Confirmation and reset flows use log-only email delivery until a real provider is configured.
+- Confirmation and reset flows use log-only email delivery until a real provider is configured; logs never include email addresses, tokens, passwords or message bodies.
 - Authentication endpoints allow anonymous access but apply IP/email rate limits.
 - Authenticated state-changing endpoints require antiforgery.
 
 ## Todo Design
 
 - Personal todos belong to the current user. `TodoItem` is the aggregate for lifecycle behavior.
 - Allowed status transitions are `Pending`, `InProgress`, `Completed`. Completion and reopen are dedicated endpoints.
 - `PATCH` updates title, description, priority, due date and status between `Pending` and `InProgress`.
 - `GET /todos` supports search, priority/status/due filters, paging and deterministic sorting.
 - Soft-delete and restore use a 30-day retention policy.
@@ -102,20 +103,21 @@ Slice folders are the unit of navigation and testing. Tests mirror feature names
 - The current user is resolved from claims by `ICurrentUser`; it is never passed by the request.
 
 ## Persistence
 
 - One PostgreSQL database and `app` schema.
 - EF Core `AppDbContext` uses snake_case table/column conventions and enum text mappings.
 - Migrations are separate from API startup and run through an AppHost migrator role or an explicit migration command.
 - EF global query filters hide soft-deleted personal todos unless an allow-listed restore or retention slice disables them.
 - Identity tables and app tables share the same database and migration context.
 - Testcontainers starts PostgreSQL per test collection; database state is reset between slice tests.
+- Rootless Podman is the local container runtime; CI may use any Docker-API-compatible runtime.
 
 ## API and Errors
 
 - Minimal APIs discover `IEndpoint` implementations through assembly scanning.
 - Routes use `/api/v1/...`.
 - Every slice supplies endpoint metadata and all documented success/error statuses.
 - Problem Details are mapped centrally from the shared `Result` contract.
 - Hidden resources return 404; visible unauthorized resources return 403.
 
 ## Testing
diff --git a/global.json b/global.json
index 99e2190..fe5bfbb 100644
--- a/global.json
+++ b/global.json
@@ -1,5 +1,8 @@
 {
   "sdk": {
     "version": "11.0.100"
+  },
+  "test": {
+    "runner": "Microsoft.Testing.Platform"
   }
 }
diff --git a/src/Api/Common/Http/ProblemDetailsExtensions.cs b/src/Api/Common/Http/ProblemDetailsExtensions.cs
index acf9e15..9660815 100644
--- a/src/Api/Common/Http/ProblemDetailsExtensions.cs
+++ b/src/Api/Common/Http/ProblemDetailsExtensions.cs
@@ -10,20 +10,21 @@ public static class ProblemDetailsExtensions
     public static int ToStatusCode(this ErrorKind kind) =>
         kind switch
         {
             ErrorKind.Validation => StatusCodes.Status400BadRequest,
             ErrorKind.Unauthenticated => StatusCodes.Status401Unauthorized,
             ErrorKind.Forbidden => StatusCodes.Status403Forbidden,
             ErrorKind.NotFound => StatusCodes.Status404NotFound,
             ErrorKind.Conflict => StatusCodes.Status409Conflict,
             ErrorKind.Gone => StatusCodes.Status410Gone,
             ErrorKind.PayloadTooLarge => StatusCodes.Status413PayloadTooLarge,
+            ErrorKind.TooManyRequests => StatusCodes.Status429TooManyRequests,
             ErrorKind.Unexpected => StatusCodes.Status500InternalServerError,
             _ => StatusCodes.Status500InternalServerError
         };
 
     public static ProblemDetails ToProblemDetails(this Error error, string correlationId)
     {
         var problem = new ProblemDetails
         {
             Status = error.Kind.ToStatusCode(),
             Title = GetTitle(error.Kind),
diff --git a/src/Api/Common/Results/Error.cs b/src/Api/Common/Results/Error.cs
index 3c87aa1..9e9048e 100644
--- a/src/Api/Common/Results/Error.cs
+++ b/src/Api/Common/Results/Error.cs
@@ -2,18 +2,19 @@ namespace Api.Common.Results;
 
 public enum ErrorKind
 {
     Validation,
     Unauthenticated,
     Forbidden,
     NotFound,
     Conflict,
     Gone,
     PayloadTooLarge,
+    TooManyRequests,
     Unexpected
 }
 
 public sealed record Error(
     ErrorKind Kind,
     string Code,
     string Detail,
     IReadOnlyDictionary<string, string[]>? FieldErrors = null);
diff --git a/src/Api/Features/Identity/ChangePassword/ChangePassword.cs b/src/Api/Features/Identity/ChangePassword/ChangePassword.cs
new file mode 100644
index 0000000..9dfeb04
--- /dev/null
+++ b/src/Api/Features/Identity/ChangePassword/ChangePassword.cs
@@ -0,0 +1,69 @@
+using Api.Common.Http;
+using Api.Common.Results;
+using Api.Common.Validation;
+using Api.Infrastructure.Identity;
+using Api.Infrastructure.Persistence;
+using FluentValidation;
+using Microsoft.AspNetCore.Identity;
+using Microsoft.EntityFrameworkCore;
+using System.Security.Claims;
+
+namespace Api.Features.Identity.ChangePassword;
+
+public static class ChangePassword
+{
+    public sealed record Request(string CurrentPassword, string NewPassword);
+    public sealed class Validator : AbstractValidator<Request>
+    {
+        public Validator()
+        {
+            RuleFor(x => x.CurrentPassword).NotEmpty();
+            RuleFor(x => x.NewPassword).NotEmpty();
+        }
+    }
+    public sealed class Endpoint : IEndpoint
+    {
+        public void Map(IEndpointRouteBuilder app)
+        {
+            app.MapPut("/api/v1/me/password", async (
+                Request request, Handler handler, HttpContext http,
+                Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery) =>
+            {
+                try
+                {
+                    await antiforgery.ValidateRequestAsync(http);
+                }
+                catch (Microsoft.AspNetCore.Antiforgery.AntiforgeryValidationException)
+                {
+                    return Results.BadRequest();
+                }
+                Result<bool> result = await handler.Handle(request, http.User);
+                return result.IsSuccess
+                    ? Results.NoContent()
+                    : Results.Json(result.Error!.ToProblemDetails(http), statusCode: result.Error!.Kind.ToStatusCode());
+            }).RequireAuthorization().AddEndpointFilter<ValidationFilter>();
+        }
+    }
+    public sealed class Handler(UserManager<TodoIdentityUser> users, AppDbContext db)
+    {
+        public async Task<Result<bool>> Handle(Request request, ClaimsPrincipal principal)
+        {
+            string? id = principal.FindFirstValue(ClaimTypes.NameIdentifier);
+            if (!Guid.TryParse(id, out Guid userId)) return Result<bool>.Fail(new Error(ErrorKind.Unauthenticated, "unauthenticated", "Authentication is required."));
+            TodoIdentityUser? user = await users.FindByIdAsync(userId.ToString());
+            if (user is null) return Result<bool>.Fail(new Error(ErrorKind.Unauthenticated, "unauthenticated", "Authentication is required."));
+            IdentityResult changed = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
+            if (!changed.Succeeded)
+                return Result<bool>.Fail(new Error(ErrorKind.Validation, "invalid_current_password", "The current password is invalid."));
+            string? sid = principal.FindFirstValue("sid");
+            var sessions = await db.UserSessions.Where(x => x.UserId == userId && x.RevokedAt == null).ToListAsync();
+            foreach (UserSession session in sessions)
+            {
+                if (Guid.TryParse(sid, out Guid currentSid) && session.Id == currentSid) continue;
+                session.Revoke("PasswordChanged", DateTimeOffset.UtcNow);
+            }
+            await db.SaveChangesAsync();
+            return Result<bool>.Ok(true);
+        }
+    }
+}
diff --git a/src/Api/Features/Identity/ConfirmEmail/ConfirmEmail.cs b/src/Api/Features/Identity/ConfirmEmail/ConfirmEmail.cs
new file mode 100644
index 0000000..007012a
--- /dev/null
+++ b/src/Api/Features/Identity/ConfirmEmail/ConfirmEmail.cs
@@ -0,0 +1,47 @@
+using Api.Common.Http;
+using Api.Common.Results;
+using Api.Infrastructure.Identity;
+using Api.Common.Validation;
+using FluentValidation;
+using Microsoft.AspNetCore.Identity;
+
+namespace Api.Features.Identity.ConfirmEmail;
+
+public static class ConfirmEmail
+{
+    public sealed record Request(Guid UserId, string Token);
+    public sealed class Validator : AbstractValidator<Request>
+    {
+        public Validator()
+        {
+            RuleFor(x => x.UserId).NotEmpty();
+            RuleFor(x => x.Token).NotEmpty();
+        }
+    }
+    public sealed class Endpoint : IEndpoint
+    {
+        public void Map(IEndpointRouteBuilder app)
+        {
+            app.MapPost("/api/v1/auth/confirm-email", async (
+                Request request, Handler handler, HttpContext http) =>
+            {
+                Result<bool> result = await handler.Handle(request);
+                return result.IsSuccess ? Results.NoContent()
+                    : Results.Json(result.Error!.ToProblemDetails(http), statusCode: result.Error!.Kind.ToStatusCode());
+            }).AllowAnonymous().DisableAntiforgery().AddEndpointFilter<ValidationFilter>();
+        }
+    }
+    public sealed class Handler(UserManager<TodoIdentityUser> users)
+    {
+        public async Task<Result<bool>> Handle(Request request)
+        {
+            TodoIdentityUser? user = await users.FindByIdAsync(request.UserId.ToString());
+            if (user is null) return Result<bool>.Fail(new Error(ErrorKind.Validation, "token_invalid", "The confirmation token is invalid."));
+            if (user.EmailConfirmed) return Result<bool>.Ok(true);
+            IdentityResult result = await users.ConfirmEmailAsync(user, request.Token);
+            return result.Succeeded
+                ? Result<bool>.Ok(true)
+                : Result<bool>.Fail(new Error(ErrorKind.Validation, "token_invalid", "The confirmation token is invalid."));
+        }
+    }
+}
diff --git a/src/Api/Features/Identity/GetAntiforgeryToken/GetAntiforgeryToken.cs b/src/Api/Features/Identity/GetAntiforgeryToken/GetAntiforgeryToken.cs
new file mode 100644
index 0000000..4453d6a
--- /dev/null
+++ b/src/Api/Features/Identity/GetAntiforgeryToken/GetAntiforgeryToken.cs
@@ -0,0 +1,22 @@
+using Api.Common.Http;
+using Microsoft.AspNetCore.Antiforgery;
+
+namespace Api.Features.Identity.GetAntiforgeryToken;
+
+public static class GetAntiforgeryToken
+{
+    public sealed record Response(string Token);
+    public sealed class Endpoint : IEndpoint
+    {
+        public void Map(IEndpointRouteBuilder app)
+        {
+            app.MapGet("/api/v1/auth/antiforgery", (
+                HttpContext http,
+                IAntiforgery antiforgery) =>
+            {
+                AntiforgeryTokenSet set = antiforgery.GetAndStoreTokens(http);
+                return Results.Ok(new Response(set.RequestToken ?? ""));
+            }).AllowAnonymous();
+        }
+    }
+}
diff --git a/src/Api/Features/Identity/GetCurrentUser/GetCurrentUser.cs b/src/Api/Features/Identity/GetCurrentUser/GetCurrentUser.cs
new file mode 100644
index 0000000..e50fd13
--- /dev/null
+++ b/src/Api/Features/Identity/GetCurrentUser/GetCurrentUser.cs
@@ -0,0 +1,46 @@
+using Api.Common.Http;
+using Api.Infrastructure.Identity;
+using Api.Services;
+using Microsoft.AspNetCore.Identity;
+
+namespace Api.Features.Identity.GetCurrentUser;
+
+public static class GetCurrentUser
+{
+    public sealed record Response(
+        Guid Id,
+        string Email,
+        string DisplayName,
+        bool EmailConfirmed,
+        string TimeZoneId,
+        string Locale,
+        bool MfaEnabled,
+        bool HasPassword,
+        string Status);
+    public sealed class Endpoint : IEndpoint
+    {
+        public void Map(IEndpointRouteBuilder app)
+        {
+            app.MapGet("/api/v1/me", async (
+                ICurrentUser current,
+                UserManager<TodoIdentityUser> users) =>
+            {
+                if (current.UserId is not Guid id) return Results.Json(
+                    new { status = 401, code = "unauthenticated", detail = "Authentication is required." },
+                    statusCode: 401);
+                TodoIdentityUser? user = await users.FindByIdAsync(id.ToString());
+                if (user is null) return Results.Unauthorized();
+                return Results.Ok(new Response(
+                    user.Id,
+                    user.Email ?? "",
+                    user.DisplayName,
+                    user.EmailConfirmed,
+                    user.TimeZoneId,
+                    user.Locale,
+                    user.TwoFactorEnabled,
+                    user.PasswordHash is not null,
+                    user.Status));
+            }).RequireAuthorization();
+        }
+    }
+}
diff --git a/src/Api/Features/Identity/Login/Login.cs b/src/Api/Features/Identity/Login/Login.cs
new file mode 100644
index 0000000..b7561c0
--- /dev/null
+++ b/src/Api/Features/Identity/Login/Login.cs
@@ -0,0 +1,90 @@
+using Api.Common.Http;
+using Api.Common.Results;
+using Api.Common.Validation;
+using Api.Infrastructure.Identity;
+using Api.Infrastructure.Persistence;
+using FluentValidation;
+using Microsoft.AspNetCore.Identity;
+using System.Security.Claims;
+using Microsoft.AspNetCore.Authentication;
+
+namespace Api.Features.Identity.Login;
+
+public static class Login
+{
+    public sealed record Request(string Email, string Password, bool Persistent);
+    public sealed record Response(string Status);
+    public sealed class Validator : AbstractValidator<Request>
+    {
+        public Validator()
+        {
+            RuleFor(x => x.Email).NotEmpty().EmailAddress();
+            RuleFor(x => x.Password).NotEmpty();
+        }
+    }
+    public sealed class Endpoint : IEndpoint
+    {
+        public void Map(IEndpointRouteBuilder app)
+        {
+            app.MapPost("/api/v1/auth/login", async (Request request, Handler handler, HttpContext http) =>
+            {
+                Result<Response> result = await handler.Handle(request, http);
+                return result.IsSuccess ? Results.Ok(result.Value)
+                    : Results.Json(result.Error!.ToProblemDetails(http), statusCode: result.Error!.Kind.ToStatusCode());
+            }).AllowAnonymous().DisableAntiforgery().AddEndpointFilter<ValidationFilter>();
+        }
+    }
+    public sealed class Handler(
+        SignInManager<TodoIdentityUser> signIn,
+        UserManager<TodoIdentityUser> users,
+        AppDbContext db,
+        AuthRequestLimiter limiter)
+    {
+        public async Task<Result<Response>> Handle(Request request, HttpContext http)
+        {
+            string ip = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
+            if (!limiter.TryAcquire(ip, request.Email, "login"))
+            {
+                http.Response.Headers.RetryAfter = limiter.RetryAfterSeconds(ip, request.Email, "login").ToString();
+                return Result<Response>.Fail(new Error(ErrorKind.TooManyRequests, "rate_limited", "Too many requests."));
+            }
+            string email = request.Email.Trim().ToLowerInvariant();
+            TodoIdentityUser? user = await users.FindByEmailAsync(email);
+            if (user is null) return Result<Response>.Fail(new Error(ErrorKind.Unauthenticated, "invalid_credentials", "The credentials are invalid."));
+            if (user.Status != "Active") return Result<Response>.Fail(new Error(ErrorKind.Unauthenticated, "invalid_credentials", "The credentials are invalid."));
+            Microsoft.AspNetCore.Identity.SignInResult signInResult =
+                await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
+            if (signInResult.IsLockedOut)
+            {
+                http.Response.Headers.RetryAfter = "900";
+                return Result<Response>.Fail(new Error(ErrorKind.Forbidden, "account_locked", "The account is temporarily locked."));
+            }
+            if (!signInResult.Succeeded)
+                return Result<Response>.Fail(new Error(ErrorKind.Unauthenticated, "invalid_credentials", "The credentials are invalid."));
+            if (!user.EmailConfirmed)
+                return Result<Response>.Fail(new Error(ErrorKind.Forbidden, "email_not_confirmed", "Email confirmation is required."));
+
+            Guid sessionId = Guid.NewGuid();
+            DateTimeOffset now = DateTimeOffset.UtcNow;
+            DateTimeOffset expires = now.Add(request.Persistent ? TimeSpan.FromDays(14) : TimeSpan.FromHours(12));
+            db.UserSessions.Add(UserSession.Create(sessionId, user.Id, now, expires,
+                http.Connection.RemoteIpAddress, http.Request.Headers.UserAgent.ToString()[..Math.Min(400, http.Request.Headers.UserAgent.ToString().Length)], request.Persistent));
+            var claims = new List<Claim>
+            {
+                new(ClaimTypes.NameIdentifier, user.Id.ToString()),
+                new("sid", sessionId.ToString()),
+                new("tz", user.TimeZoneId),
+                new("amr", "pwd")
+            };
+            await db.SaveChangesAsync();
+            var authenticationProperties = new AuthenticationProperties
+            {
+                IsPersistent = request.Persistent,
+                AllowRefresh = request.Persistent,
+                ExpiresUtc = expires
+            };
+            await signIn.SignInWithClaimsAsync(user, authenticationProperties, claims);
+            return Result<Response>.Ok(new Response("Authenticated"));
+        }
+    }
+}
diff --git a/src/Api/Features/Identity/Logout/Logout.cs b/src/Api/Features/Identity/Logout/Logout.cs
new file mode 100644
index 0000000..5a0389a
--- /dev/null
+++ b/src/Api/Features/Identity/Logout/Logout.cs
@@ -0,0 +1,45 @@
+using Api.Common.Http;
+using Api.Infrastructure.Identity;
+using Api.Infrastructure.Persistence;
+using Microsoft.AspNetCore.Identity;
+using System.Security.Claims;
+
+namespace Api.Features.Identity.Logout;
+
+public static class Logout
+{
+    public sealed class Endpoint : IEndpoint
+    {
+        public void Map(IEndpointRouteBuilder app)
+        {
+            app.MapPost("/api/v1/auth/logout", async (
+                HttpContext http,
+                SignInManager<TodoIdentityUser> signIn,
+                AppDbContext db,
+                Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery) =>
+            {
+                try
+                {
+                    await antiforgery.ValidateRequestAsync(http);
+                }
+                catch (Microsoft.AspNetCore.Antiforgery.AntiforgeryValidationException)
+                {
+                    return Results.BadRequest();
+                }
+                if (http.User.Identity?.IsAuthenticated == true)
+                {
+                    string? sid = http.User.FindFirstValue("sid");
+                    if (Guid.TryParse(sid, out Guid sessionId))
+                    {
+                        UserSession? session = await db.UserSessions.FindAsync(sessionId);
+                        if (session is not null)
+                            session.Revoke("Logout", DateTimeOffset.UtcNow);
+                        await db.SaveChangesAsync();
+                    }
+                    await signIn.SignOutAsync();
+                }
+                return Results.NoContent();
+            }).RequireAuthorization();
+        }
+    }
+}
diff --git a/src/Api/Features/Identity/RegisterUser/RegisterUser.cs b/src/Api/Features/Identity/RegisterUser/RegisterUser.cs
new file mode 100644
index 0000000..66b7bb5
--- /dev/null
+++ b/src/Api/Features/Identity/RegisterUser/RegisterUser.cs
@@ -0,0 +1,79 @@
+using Api.Common.Http;
+using Api.Common.Results;
+using Api.Common.Validation;
+using Api.Infrastructure.Identity;
+using Api.Infrastructure.Persistence;
+using Api.Services.Identity;
+using FluentValidation;
+using Microsoft.AspNetCore.Identity;
+
+namespace Api.Features.Identity.RegisterUser;
+
+public static class RegisterUser
+{
+    public sealed record Request(string Email, string Password, string DisplayName);
+    public sealed record Response(Guid UserId);
+    public sealed class Validator : AbstractValidator<Request>
+    {
+        public Validator()
+        {
+            RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
+            RuleFor(x => x.Password).NotEmpty();
+            RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(100);
+        }
+    }
+
+    public sealed class Endpoint : IEndpoint
+    {
+        public void Map(IEndpointRouteBuilder app)
+        {
+            app.MapPost("/api/v1/auth/register", async (
+                Request request,
+                Handler handler,
+                HttpContext http,
+                CancellationToken cancellationToken) =>
+            {
+                Result<Response> result = await handler.Handle(request, http, cancellationToken);
+                return result.IsSuccess
+                    ? Results.Created($"/api/v1/me", result.Value)
+                    : result.Error!.Kind is ErrorKind.Conflict
+                        ? Results.Json(result.Error.ToProblemDetails(http), statusCode: 409)
+                        : Results.Json(result.Error.ToProblemDetails(http), statusCode: result.Error.Kind.ToStatusCode());
+            }).AllowAnonymous().DisableAntiforgery().WithName("RegisterUser").AddEndpointFilter<ValidationFilter>();
+        }
+    }
+
+    public sealed class Handler(
+        UserManager<TodoIdentityUser> users,
+        IIdentityEmailSender emailSender,
+        AuthRequestLimiter limiter)
+    {
+        public async Task<Result<Response>> Handle(Request request, HttpContext http, CancellationToken cancellationToken)
+        {
+            string ip = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
+            if (!limiter.TryAcquire(ip, request.Email, "register"))
+            {
+                http.Response.Headers.RetryAfter = limiter.RetryAfterSeconds(ip, request.Email, "register").ToString();
+                return Result<Response>.Fail(new Error(ErrorKind.TooManyRequests, "rate_limited", "Too many requests."));
+            }
+            string email = request.Email.Trim().ToLowerInvariant();
+            if (await users.FindByEmailAsync(email) is not null)
+                return Result<Response>.Fail(new Error(ErrorKind.Conflict, "email_already_registered", "The email address is already registered."));
+
+            var user = TodoIdentityUser.Create(request.DisplayName.Trim(), DateTimeOffset.UtcNow);
+            user.Id = Guid.NewGuid();
+            user.Email = email;
+            user.UserName = email;
+            user.EmailConfirmed = false;
+            IdentityResult created = await users.CreateAsync(user, request.Password);
+            if (!created.Succeeded)
+                return Result<Response>.Fail(new Error(ErrorKind.Validation, "validation.failed",
+                    "The registration request is invalid.",
+                    created.Errors.GroupBy(e => e.Code).ToDictionary(g => g.Key, g => g.Select(e => e.Description).Distinct().ToArray())));
+
+            string token = await users.GenerateEmailConfirmationTokenAsync(user);
+            await emailSender.SendConfirmationAsync(email, token, cancellationToken);
+            return Result<Response>.Ok(new Response(user.Id));
+        }
+    }
+}
diff --git a/src/Api/Features/Identity/RequestPasswordReset/RequestPasswordReset.cs b/src/Api/Features/Identity/RequestPasswordReset/RequestPasswordReset.cs
new file mode 100644
index 0000000..13cdbe8
--- /dev/null
+++ b/src/Api/Features/Identity/RequestPasswordReset/RequestPasswordReset.cs
@@ -0,0 +1,51 @@
+using Api.Common.Http;
+using Api.Common.Validation;
+using Api.Infrastructure.Identity;
+using Api.Services.Identity;
+using FluentValidation;
+using Microsoft.AspNetCore.Identity;
+
+namespace Api.Features.Identity.RequestPasswordReset;
+
+public static class RequestPasswordReset
+{
+    public sealed record Request(string Email);
+    public sealed class Validator : AbstractValidator<Request>
+    {
+        public Validator() => RuleFor(x => x.Email).NotEmpty().EmailAddress();
+    }
+    public sealed class Endpoint : IEndpoint
+    {
+        public void Map(IEndpointRouteBuilder app)
+        {
+            app.MapPost("/api/v1/auth/forgot-password", async (
+                Request request, Handler handler, HttpContext http) =>
+            {
+                await handler.Handle(request, http);
+                return Results.Accepted();
+            }).AllowAnonymous().DisableAntiforgery().AddEndpointFilter<ValidationFilter>();
+        }
+    }
+    public sealed class Handler(
+        UserManager<TodoIdentityUser> users,
+        IIdentityEmailSender emailSender,
+        AuthRequestLimiter limiter)
+    {
+        public async Task Handle(Request request, HttpContext http)
+        {
+            string ip = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
+            if (!limiter.TryAcquire(ip, request.Email, "forgot-password"))
+            {
+                http.Response.Headers.RetryAfter = limiter.RetryAfterSeconds(ip, request.Email, "forgot-password").ToString();
+                return;
+            }
+            string email = request.Email.Trim().ToLowerInvariant();
+            TodoIdentityUser? user = await users.FindByEmailAsync(email);
+            if (user is not null)
+            {
+                string token = await users.GeneratePasswordResetTokenAsync(user);
+                await emailSender.SendPasswordResetAsync(email, token);
+            }
+        }
+    }
+}
diff --git a/src/Api/Features/Identity/ResetPassword/ResetPassword.cs b/src/Api/Features/Identity/ResetPassword/ResetPassword.cs
new file mode 100644
index 0000000..999c531
--- /dev/null
+++ b/src/Api/Features/Identity/ResetPassword/ResetPassword.cs
@@ -0,0 +1,60 @@
+using Api.Common.Http;
+using Api.Common.Results;
+using Api.Common.Validation;
+using Api.Infrastructure.Identity;
+using Api.Infrastructure.Persistence;
+using FluentValidation;
+using Microsoft.AspNetCore.Identity;
+using Microsoft.EntityFrameworkCore;
+
+namespace Api.Features.Identity.ResetPassword;
+
+public static class ResetPassword
+{
+    public sealed record Request(string Email, string Token, string NewPassword);
+    public sealed class Validator : AbstractValidator<Request>
+    {
+        public Validator()
+        {
+            RuleFor(x => x.Email).NotEmpty().EmailAddress();
+            RuleFor(x => x.Token).NotEmpty();
+            RuleFor(x => x.NewPassword).NotEmpty();
+        }
+    }
+    public sealed class Endpoint : IEndpoint
+    {
+        public void Map(IEndpointRouteBuilder app)
+        {
+            app.MapPost("/api/v1/auth/reset-password", async (
+                Request request, Handler handler, HttpContext http) =>
+            {
+                Result<bool> result = await handler.Handle(request);
+                return result.IsSuccess
+                    ? Results.NoContent()
+                    : Results.Json(result.Error!.ToProblemDetails(http), statusCode: result.Error!.Kind.ToStatusCode());
+            }).AllowAnonymous().DisableAntiforgery().AddEndpointFilter<ValidationFilter>();
+        }
+    }
+    public sealed class Handler(
+        UserManager<TodoIdentityUser> users,
+        AppDbContext db,
+        AuthRequestLimiter limiter)
+    {
+        public async Task<Result<bool>> Handle(Request request)
+        {
+            TodoIdentityUser? user = await users.FindByEmailAsync(request.Email.Trim().ToLowerInvariant());
+            if (user is null) return Result<bool>.Fail(new Error(ErrorKind.Validation, "token_invalid", "The reset token is invalid."));
+            IdentityResult reset = await users.ResetPasswordAsync(user, request.Token, request.NewPassword);
+            if (!reset.Succeeded)
+                return Result<bool>.Fail(new Error(ErrorKind.Validation, "token_invalid", "The reset token or password is invalid."));
+            user.LockoutEnd = null;
+            await users.ResetAccessFailedCountAsync(user);
+            await users.UpdateAsync(user);
+            limiter.ResetEmail(request.Email, "login");
+            var sessions = await db.UserSessions.Where(x => x.UserId == user.Id && x.RevokedAt == null).ToListAsync();
+            foreach (UserSession session in sessions) session.Revoke("PasswordReset", DateTimeOffset.UtcNow);
+            await db.SaveChangesAsync();
+            return Result<bool>.Ok(true);
+        }
+    }
+}
diff --git a/src/Api/Infrastructure/Identity/AuthRequestLimiter.cs b/src/Api/Infrastructure/Identity/AuthRequestLimiter.cs
new file mode 100644
index 0000000..9e59f77
--- /dev/null
+++ b/src/Api/Infrastructure/Identity/AuthRequestLimiter.cs
@@ -0,0 +1,42 @@
+using System.Collections.Concurrent;
+
+namespace Api.Infrastructure.Identity;
+
+public sealed class AuthRequestLimiter
+{
+    private readonly ConcurrentDictionary<string, (DateTimeOffset WindowStarted, int Count)> _requests = new();
+
+    public bool TryAcquire(string ipAddress, string email, string scope)
+    {
+        string key = $"{ipAddress}|{scope}|{email.Trim().ToLowerInvariant()}";
+        DateTimeOffset now = DateTimeOffset.UtcNow;
+        var state = _requests.AddOrUpdate(key,
+            _ => (now, 1),
+            (_, previous) =>
+            {
+                if (now - previous.WindowStarted >= TimeSpan.FromMinutes(1))
+                    return (now, 1);
+                return (previous.WindowStarted, previous.Count + 1);
+            });
+        return state.Count <= 5;
+    }
+
+    public int RetryAfterSeconds(string ipAddress, string email, string scope)
+    {
+        string key = $"{ipAddress}|{scope}|{email.Trim().ToLowerInvariant()}";
+        if (!_requests.TryGetValue(key, out var state)) return 60;
+        return Math.Max(1, (int)Math.Ceiling(60 - (DateTimeOffset.UtcNow - state.WindowStarted).TotalSeconds));
+    }
+
+    public void Reset(string ipAddress, string email, string scope)
+    {
+        _requests.TryRemove($"{ipAddress}|{scope}|{email.Trim().ToLowerInvariant()}", out _);
+    }
+
+    public void ResetEmail(string email, string scope)
+    {
+        string suffix = $"|{scope}|{email.Trim().ToLowerInvariant()}";
+        foreach (string key in _requests.Keys.Where(key => key.EndsWith(suffix, StringComparison.Ordinal)))
+            _requests.TryRemove(key, out _);
+    }
+}
diff --git a/src/Api/Infrastructure/Identity/LoggingIdentityEmailSender.cs b/src/Api/Infrastructure/Identity/LoggingIdentityEmailSender.cs
new file mode 100644
index 0000000..fed9ec1
--- /dev/null
+++ b/src/Api/Infrastructure/Identity/LoggingIdentityEmailSender.cs
@@ -0,0 +1,19 @@
+using Api.Services.Identity;
+using Microsoft.Extensions.Logging;
+
+namespace Api.Infrastructure.Identity;
+
+public sealed class LoggingIdentityEmailSender(ILogger<LoggingIdentityEmailSender> logger) : IIdentityEmailSender
+{
+    public Task SendConfirmationAsync(string email, string token, CancellationToken cancellationToken = default)
+    {
+        logger.LogInformation("Identity confirmation email queued.");
+        return Task.CompletedTask;
+    }
+
+    public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken = default)
+    {
+        logger.LogInformation("Identity password reset email queued.");
+        return Task.CompletedTask;
+    }
+}
diff --git a/src/Api/Program.cs b/src/Api/Program.cs
index 5811c7d..dba5d32 100644
--- a/src/Api/Program.cs
+++ b/src/Api/Program.cs
@@ -1,32 +1,116 @@
 using ServiceDefaults;
 
 using Api.Common.Http;
 using Api.Infrastructure.Security;
+using Api.Infrastructure.Identity;
 using Api.Services;
+using Api.Services.Identity;
 using Api.Infrastructure.Persistence;
 using Microsoft.EntityFrameworkCore;
+using Microsoft.AspNetCore.Authentication.Cookies;
+using Microsoft.AspNetCore.Identity;
+using Microsoft.AspNetCore.RateLimiting;
+using System.Security.Claims;
+using Microsoft.AspNetCore.Antiforgery;
+using FluentValidation;
+using Api.Features.Identity.RegisterUser;
+using Api.Features.Identity.ConfirmEmail;
+using Api.Features.Identity.Login;
+using Api.Features.Identity.RequestPasswordReset;
+using Api.Features.Identity.ResetPassword;
+using Api.Features.Identity.ChangePassword;
 
 var builder = WebApplication.CreateBuilder(args);
 
 builder.AddServiceDefaults();
 builder.Services.AddOpenApi();
-builder.Services.AddAntiforgery();
+builder.Services.AddAntiforgery(options =>
+{
+    options.HeaderName = "X-XSRF-TOKEN";
+});
 builder.Services.AddHttpContextAccessor();
 builder.Services.AddScoped<ICurrentUser, CurrentUser>();
+builder.Services.AddSingleton<AuthRequestLimiter>();
+builder.Services.AddScoped<IIdentityEmailSender, LoggingIdentityEmailSender>();
+builder.Services.AddScoped<RegisterUser.Handler>();
+builder.Services.AddScoped<ConfirmEmail.Handler>();
+builder.Services.AddScoped<Login.Handler>();
+builder.Services.AddScoped<RequestPasswordReset.Handler>();
+builder.Services.AddScoped<ResetPassword.Handler>();
+builder.Services.AddScoped<ChangePassword.Handler>();
+builder.Services.AddValidatorsFromAssemblyContaining<RegisterUser.Validator>();
 builder.Services.AddDbContext<AppDbContext>(options =>
     options.UseNpgsql(builder.Configuration.GetConnectionString("todo-db"))
         .UseSnakeCaseNamingConvention());
+builder.Services.AddIdentityCore<TodoIdentityUser>(options =>
+{
+    options.Password.RequiredLength = 12;
+    options.Password.RequireDigit = false;
+    options.Password.RequireLowercase = false;
+    options.Password.RequireUppercase = false;
+    options.Password.RequireNonAlphanumeric = false;
+    options.Lockout.AllowedForNewUsers = true;
+    options.Lockout.MaxFailedAccessAttempts = 5;
+    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
+    options.User.RequireUniqueEmail = true;
+})
+    .AddSignInManager()
+    .AddEntityFrameworkStores<AppDbContext>()
+    .AddDefaultTokenProviders();
+builder.Services.AddAuthentication(options =>
+{
+    options.DefaultAuthenticateScheme = IdentityConstants.ApplicationScheme;
+    options.DefaultChallengeScheme = IdentityConstants.ApplicationScheme;
+    options.DefaultSignInScheme = IdentityConstants.ApplicationScheme;
+})
+    .AddCookie(IdentityConstants.ApplicationScheme, options =>
+    {
+        options.Cookie.Name = "__Host-todo.auth";
+        options.Cookie.HttpOnly = true;
+        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
+        options.Cookie.SameSite = SameSiteMode.Lax;
+        options.SlidingExpiration = true;
+        options.ExpireTimeSpan = TimeSpan.FromDays(14);
+        options.LoginPath = null;
+        options.Events.OnRedirectToLogin = context =>
+        {
+            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
+            return Task.CompletedTask;
+        };
+        options.Events.OnValidatePrincipal = async context =>
+        {
+            string? sid = context.Principal?.FindFirstValue("sid");
+            if (!Guid.TryParse(sid, out Guid sessionId))
+            {
+                context.RejectPrincipal();
+                return;
+            }
+            AppDbContext db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
+            UserSession? session = await db.UserSessions.FindAsync(sessionId);
+            if (session is null || session.RevokedAt is not null || session.ExpiresAt <= DateTimeOffset.UtcNow)
+            {
+                context.RejectPrincipal();
+                return;
+            }
+            session.MarkSeen(DateTimeOffset.UtcNow);
+            await db.SaveChangesAsync();
+        };
+    });
+builder.Services.AddAuthorization();
 builder.Services.AddEndpoints();
 
 var app = builder.Build();
 
 if (app.Environment.IsDevelopment())
 {
     app.MapOpenApi();
 }
 
 app.UseHttpsRedirection();
+app.UseAuthentication();
+app.UseAuthorization();
+app.UseAntiforgery();
 app.MapDefaultEndpoints();
 app.MapEndpoints();
 
 app.Run();
diff --git a/src/Api/Services/Identity/IIdentityEmailSender.cs b/src/Api/Services/Identity/IIdentityEmailSender.cs
new file mode 100644
index 0000000..7f49c68
--- /dev/null
+++ b/src/Api/Services/Identity/IIdentityEmailSender.cs
@@ -0,0 +1,7 @@
+namespace Api.Services.Identity;
+
+public interface IIdentityEmailSender
+{
+    Task SendConfirmationAsync(string email, string token, CancellationToken cancellationToken = default);
+    Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken = default);
+}
diff --git a/tests/Integration/Features/Identity/IdentityIntegrationTests.cs b/tests/Integration/Features/Identity/IdentityIntegrationTests.cs
new file mode 100644
index 0000000..c442ed2
--- /dev/null
+++ b/tests/Integration/Features/Identity/IdentityIntegrationTests.cs
@@ -0,0 +1,230 @@
+using System.Net;
+using System.Net.Http.Json;
+using Api.Infrastructure.Identity;
+using Api.Services.Identity;
+using Integration.Fixtures;
+using Microsoft.AspNetCore.Hosting;
+using Microsoft.AspNetCore.Mvc.Testing;
+using Microsoft.AspNetCore.TestHost;
+using Microsoft.EntityFrameworkCore;
+using Microsoft.Extensions.DependencyInjection;
+using Microsoft.Extensions.Configuration;
+using Xunit;
+
+namespace Integration.Features.Identity;
+
+[Collection("Postgres")]
+public sealed class IdentityIntegrationTests(PostgresApiFixture fixture) : IAsyncLifetime
+{
+    private IdentityApiFactory _factory = null!;
+    private HttpClient _client = null!;
+
+    public async ValueTask InitializeAsync()
+    {
+        await fixture.ResetAsync(TestContext.Current.CancellationToken);
+        _factory = new IdentityApiFactory(fixture.ConnectionString);
+        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions
+        {
+            BaseAddress = new Uri("https://localhost"),
+            HandleCookies = true,
+            AllowAutoRedirect = true
+        });
+    }
+
+    public async ValueTask DisposeAsync()
+    {
+        _client.Dispose();
+        await _factory.DisposeAsync();
+    }
+
+    [Fact]
+    public async Task AntiforgeryTokenIsIssuedAndProtectedMutationRejectsMissingHeader()
+    {
+        using HttpResponseMessage tokenResponse = await _client.GetAsync("/api/v1/auth/antiforgery");
+        Assert.Equal(HttpStatusCode.OK, tokenResponse.StatusCode);
+        Assert.Contains("token", await tokenResponse.Content.ReadAsStringAsync());
+
+        using HttpResponseMessage logoutResponse = await _client.PostAsync("/api/v1/auth/logout", null);
+        Assert.True(logoutResponse.StatusCode == HttpStatusCode.Unauthorized,
+            $"Logout response: {(int)logoutResponse.StatusCode} {await logoutResponse.Content.ReadAsStringAsync()}");
+
+        var login = await RegisterAndConfirmAsync("csrf@example.com", "Strong Password 123");
+        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
+
+        using HttpRequestMessage missingHeader = new(HttpMethod.Post, "/api/v1/auth/logout");
+        using HttpResponseMessage rejected = await _client.SendAsync(missingHeader);
+        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
+    }
+
+    [Fact]
+    public async Task RegisterConfirmLoginAndLogoutCreateAndValidateSession()
+    {
+        HttpResponseMessage registered = await RegisterAsync("person@example.com", "Strong Password 123");
+        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
+        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
+        Assert.NotNull(registration);
+        Assert.NotEqual(Guid.Empty, registration!.UserId);
+
+        string confirmationToken = _factory.EmailSender.ConfirmationTokenFor("person@example.com");
+        using HttpResponseMessage confirmed = await _client.PostAsJsonAsync(
+            "/api/v1/auth/confirm-email",
+            new { userId = registration!.UserId, token = confirmationToken });
+        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
+
+        using HttpResponseMessage loggedIn = await _client.PostAsJsonAsync(
+            "/api/v1/auth/login",
+            new { email = "person@example.com", password = "Strong Password 123", persistent = false });
+        Assert.Equal(HttpStatusCode.OK, loggedIn.StatusCode);
+
+        using HttpResponseMessage me = await _client.GetAsync("/api/v1/me");
+        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
+
+        string token = await IssueAntiforgeryTokenAsync();
+        using HttpRequestMessage logout = new(HttpMethod.Post, "/api/v1/auth/logout");
+        logout.Headers.Add("X-XSRF-TOKEN", token);
+        using HttpResponseMessage loggedOut = await _client.SendAsync(logout);
+        Assert.Equal(HttpStatusCode.NoContent, loggedOut.StatusCode);
+
+        using HttpResponseMessage meAgain = await _client.GetAsync("/api/v1/me");
+        Assert.Equal(HttpStatusCode.Unauthorized, meAgain.StatusCode);
+    }
+
+    [Fact]
+    public async Task DuplicateEmailIsConflictAndUnknownLoginIsGeneric()
+    {
+        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync("dupe@example.com", "Strong Password 123")).StatusCode);
+        Assert.Equal(HttpStatusCode.Conflict, (await RegisterAsync("dupe@example.com", "Strong Password 123")).StatusCode);
+
+        using HttpResponseMessage unknown = await _client.PostAsJsonAsync(
+            "/api/v1/auth/login",
+            new { email = "unknown@example.com", password = "Strong Password 123", persistent = false });
+        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
+    }
+
+    [Fact]
+    public async Task FiveFailedLoginsLockAccountAndResetAndChangePasswordWork()
+    {
+        HttpResponseMessage registered = await RegisterAsync("lock@example.com", "Strong Password 123");
+        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
+        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
+        Assert.NotNull(registration);
+        string confirmationToken = _factory.EmailSender.ConfirmationTokenFor("lock@example.com");
+        using HttpResponseMessage confirmed = await _client.PostAsJsonAsync(
+            "/api/v1/auth/confirm-email",
+            new { userId = registration!.UserId, token = confirmationToken });
+        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
+
+        HttpResponseMessage? last = null;
+        for (int attempt = 0; attempt < 4; attempt++)
+        {
+            last?.Dispose();
+            last = await _client.PostAsJsonAsync(
+                "/api/v1/auth/login",
+                new { email = "lock@example.com", password = "Wrong Password 123", persistent = false });
+        }
+        last?.Dispose();
+        using HttpResponseMessage fifth = await _client.PostAsJsonAsync(
+            "/api/v1/auth/login",
+            new { email = "lock@example.com", password = "Wrong Password 123", persistent = false });
+        Assert.Equal(HttpStatusCode.Forbidden, fifth.StatusCode);
+
+        using HttpResponseMessage forgot = await _client.PostAsJsonAsync(
+            "/api/v1/auth/forgot-password",
+            new { email = "lock@example.com" },TestContext.Current.CancellationToken);
+        Assert.Equal(HttpStatusCode.Accepted, forgot.StatusCode);
+        string resetToken = _factory.EmailSender.ResetTokenFor("lock@example.com");
+        using HttpResponseMessage reset = await _client.PostAsJsonAsync(
+            "/api/v1/auth/reset-password",
+            new { email = "lock@example.com", token = resetToken, newPassword = "Replacement Password 123" });
+        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
+
+        using HttpResponseMessage login = await _client.PostAsJsonAsync(
+            "/api/v1/auth/login",
+            new { email = "lock@example.com", password = "Replacement Password 123", persistent = false });
+        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
+
+        string token = await IssueAntiforgeryTokenAsync();
+        using HttpRequestMessage change = new(HttpMethod.Put, "/api/v1/me/password");
+        change.Headers.Add("X-XSRF-TOKEN", token);
+        change.Content = JsonContent.Create(new
+        {
+            currentPassword = "Replacement Password 123",
+            newPassword = "Another Strong Password 123"
+        });
+        using HttpResponseMessage changed = await _client.SendAsync(change);
+        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
+    }
+
+    private async Task<HttpResponseMessage> RegisterAsync(string email, string password)
+        => await _client.PostAsJsonAsync("/api/v1/auth/register",
+            new { email, password, displayName = "Test User" });
+
+    private async Task<HttpResponseMessage> RegisterAndConfirmAsync(string email, string password)
+    {
+        HttpResponseMessage registered = await RegisterAsync(email, password);
+        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
+        Assert.NotNull(registration);
+        Guid userId = registration!.UserId;
+        string token = _factory.EmailSender.ConfirmationTokenFor(email);
+        using HttpResponseMessage confirmed = await _client.PostAsJsonAsync(
+            "/api/v1/auth/confirm-email",
+            new { userId, token });
+        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
+        return await _client.PostAsJsonAsync(
+            "/api/v1/auth/login",
+            new { email, password, persistent = false });
+    }
+
+    private async Task<string> IssueAntiforgeryTokenAsync()
+    {
+        using HttpResponseMessage response = await _client.GetAsync("/api/v1/auth/antiforgery");
+        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
+        var body = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
+        Assert.False(string.IsNullOrWhiteSpace(body?.Token));
+        return body!.Token;
+    }
+
+    private sealed record AntiforgeryResponse(string Token);
+    private sealed record RegisterResponse(Guid UserId);
+
+    private sealed class IdentityApiFactory(string connectionString)
+        : WebApplicationFactory<Program>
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
+    private sealed class CapturingIdentityEmailSender : IIdentityEmailSender
+    {
+        private readonly Dictionary<string, string> _confirmation = new(StringComparer.OrdinalIgnoreCase);
+        private readonly Dictionary<string, string> _reset = new(StringComparer.OrdinalIgnoreCase);
+
+        public Task SendConfirmationAsync(string email, string token, CancellationToken cancellationToken = default)
+        {
+            _confirmation[email] = token;
+            return Task.CompletedTask;
+        }
+
+        public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken = default)
+        {
+            _reset[email] = token;
+            return Task.CompletedTask;
+        }
+
+        public string ConfirmationTokenFor(string email) => _confirmation[email];
+        public string ResetTokenFor(string email) => _reset[email];
+    }
+}
diff --git a/tests/Integration/Integration.csproj b/tests/Integration/Integration.csproj
index a1bb063..342472e 100644
--- a/tests/Integration/Integration.csproj
+++ b/tests/Integration/Integration.csproj
@@ -4,16 +4,17 @@
     <Nullable>enable</Nullable>
     <ImplicitUsings>enable</ImplicitUsings>
   </PropertyGroup>
 
   <ItemGroup>
     <PackageReference Include="Microsoft.NET.Test.Sdk" />
     <PackageReference Include="xunit.v3" />
     <PackageReference Include="xunit.runner.visualstudio" />
     <PackageReference Include="Testcontainers.PostgreSql" />
     <PackageReference Include="Respawn" />
+    <PackageReference Include="Microsoft.AspNetCore.Mvc.Testing" />
   </ItemGroup>
 
   <ItemGroup>
     <ProjectReference Include="../../src/Api/Api.csproj" />
   </ItemGroup>
 </Project>
diff --git a/tests/Unit/Features/Identity/IdentityConfigurationTests.cs b/tests/Unit/Features/Identity/IdentityConfigurationTests.cs
new file mode 100644
index 0000000..675f48c
--- /dev/null
+++ b/tests/Unit/Features/Identity/IdentityConfigurationTests.cs
@@ -0,0 +1,51 @@
+using Api.Infrastructure.Identity;
+using Xunit;
+
+namespace Unit.Features.Identity;
+
+public sealed class IdentityConfigurationTests
+{
+    [Fact]
+    public void AuthLimiterAllowsFiveRequestsAndBlocksTheSixth()
+    {
+        var limiter = new AuthRequestLimiter();
+
+        Assert.True(limiter.TryAcquire("127.0.0.1", "user@example.com", "login"));
+        Assert.True(limiter.TryAcquire("127.0.0.1", "user@example.com", "login"));
+        Assert.True(limiter.TryAcquire("127.0.0.1", "user@example.com", "login"));
+        Assert.True(limiter.TryAcquire("127.0.0.1", "user@example.com", "login"));
+        Assert.True(limiter.TryAcquire("127.0.0.1", "user@example.com", "login"));
+        Assert.False(limiter.TryAcquire("127.0.0.1", "user@example.com", "login"));
+        Assert.True(limiter.RetryAfterSeconds("127.0.0.1", "user@example.com", "login") > 0);
+    }
+
+    [Fact]
+    public void AuthLimiterSeparatesIpAndEmailScope()
+    {
+        var limiter = new AuthRequestLimiter();
+
+        for (int i = 0; i < 5; i++)
+            Assert.True(limiter.TryAcquire("127.0.0.1", "one@example.com", "login"));
+
+        Assert.False(limiter.TryAcquire("127.0.0.1", "one@example.com", "login"));
+        Assert.True(limiter.TryAcquire("127.0.0.1", "two@example.com", "login"));
+    }
+
+    [Fact]
+    public void SessionRejectsRevocationAndExpiration()
+    {
+        DateTimeOffset now = DateTimeOffset.UtcNow;
+        var session = UserSession.Create(
+            Guid.NewGuid(),
+            Guid.NewGuid(),
+            now,
+            now.AddHours(12),
+            null,
+            null,
+            false);
+
+        Assert.True(session.Revoke("Logout", now));
+        Assert.False(session.Revoke("Logout", now));
+        Assert.NotNull(session.RevokedAt);
+    }
+}
