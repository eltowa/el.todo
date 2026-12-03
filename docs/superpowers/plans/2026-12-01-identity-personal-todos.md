# Identity and Personal Todos Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build an authenticated .NET 11 vertical-slice API for registration, login, password flows and the complete personal todo lifecycle with PostgreSQL-backed unit, integration, architecture and E2E tests.

**Architecture:** One `Todo.Api` application will use ASP.NET Core Minimal APIs, ASP.NET Core Identity, EF Core PostgreSQL and assembly-discovered `IEndpoint` slices. Each use case will own nested request, validator, endpoint and handler types; shared code remains in `Common`, `Domain`, `Services` and `Infrastructure`.

**Tech Stack:** .NET 11, ASP.NET Core, ASP.NET Core Identity, EF Core PostgreSQL, xUnit, Testcontainers, WebApplicationFactory, NetArchTest, Playwright, .NET Aspire.

**Spec:** `docs/superpowers/specs/2026-12-01-identity-personal-todos-design.md`

## Global Constraints

- Target `net11.0`; use PostgreSQL only for application persistence.
- Use `Guid.CreateVersion7()` and UTC `DateTimeOffset` values.
- Do not use `DateTime.Now`, `DateTime.UtcNow` or `DateTimeOffset.UtcNow`; inject `TimeProvider`.
- Use RFC 9457 problem details with `code` and `correlationId`.
- Personal todo routes live under `/api/v1/todos`; authenticated state-changing routes require antiforgery, while explicitly anonymous Identity routes remain anonymous.
- Hidden resources return 404 and visible unauthorized resources return 403.
- Use Podman's Docker-compatible rootless API for Testcontainers locally via `DOCKER_HOST=unix:///run/user/<uid>/podman/podman.sock`.
- No commit is created; every task ends with verification only.

## Review Focus

- Stale ETag and concurrency: covered in Todo update/detail integration tests.
- Duplicate/repeated state transitions: completion and reopen tests assert idempotent success.
- Hidden personal todo access: todo detail/update tests assert 404 for another user.
- Soft-delete retention: restore tests assert 409 before expiry and 410 after expiry.
- Authentication disclosure/rate limiting: login/registration tests assert safe codes and lockout.

---

### Task 1: Replace the weather scaffold with project structure and test projects

**Files:**
- Modify: `src/Api/Api.csproj`
- Modify: `src/Api/Program.cs`
- Modify: `src/Api/Api.http`
- Modify: `src/AppHost/AppHost.cs`
- Modify: `src/AppHost/AppHost.csproj`
- Modify: `el.todo.slnx`
- Create: `tests/Unit/Unit.csproj`
- Create: `tests/Integration/Integration.csproj`
- Create: `tests/Architecture/Architecture.csproj`
- Create: `Directory.Packages.props`
- Create: `tests/Directory.Build.props`

**Interfaces:**
- Produces: test project assemblies referenced by solution.

- [ ] **Step 1: Add the package manifest and test project declarations.**

Add EF Core PostgreSQL, Identity EF, OpenAPI, FluentValidation, Testcontainers, Respawn, xUnit and NetArchTest package references to centralized package management. Playwright is managed by the TypeScript E2E package in Task 8.

- [ ] **Step 2: Replace `Program.cs` with an application composition root.**

Create `builder`, register service defaults, OpenAPI and antiforgery. Identity and EF Core registrations belong to Tasks 3–4, when their DbContext and user types exist; endpoint discovery belongs to Task 2. Build, map OpenAPI and health endpoints, then `app.Run()`.

Remove the obsolete weather forecast sample request from `src/Api/Api.http`.

- [ ] **Step 3: Add Aspire PostgreSQL resources and migrator wiring.**

Add a PostgreSQL resource named `todo-db` to AppHost and pass its connection string to the API. Do not run migrations automatically from API startup.

- [ ] **Step 4: Add test projects to the solution.**

Create Unit, Integration and Architecture projects and reference `src/Api/Api.csproj` where executable code is needed. The E2E project is TypeScript and is added in Task 8, not to the .NET solution.

- [ ] **Step 5: Verify restore/build.**

Run `dotnet restore el.todo.slnx && dotnet build el.todo.slnx --no-restore`.
Expected: solution restores and builds with no weather forecast references.

### Task 2: Add common contracts, current-user, endpoints and error handling

**Files:**
- Create: `src/Api/Common/Results/Result.cs`
- Create: `src/Api/Common/Results/Error.cs`
- Create: `src/Api/Common/Http/IEndpoint.cs`
- Create: `src/Api/Common/Http/EndpointExtensions.cs`
- Create: `src/Api/Common/Http/ProblemDetailsExtensions.cs`
- Create: `src/Api/Common/Validation/ValidationFilter.cs`
- Create: `src/Api/Services/ICurrentUser.cs`
- Create: `src/Api/Infrastructure/Security/CurrentUser.cs`
- Test: `tests/Unit/Common/ResultTests.cs`

**Interfaces:**
- Produces: `ErrorOr<T>.Ok(T)`, `ErrorOr<T>.Fail(Error)`, `ErrorKind`, and `IEndpoint.Map(IEndpointRouteBuilder)`.
- Produces: `ICurrentUser.UserId`, `IsAuthenticated`.

- [ ] **Step 1: Write failing unit tests for result success/failure and HTTP status mapping.**

Add tests asserting validation→400, unauthenticated→401, forbidden→403, not found→404, conflict→409, gone→410, payload too large→413 and unexpected→500.

- [ ] **Step 2: Implement `ErrorOr<T>`, error kinds and a problem-details mapper.**

Use stable machine-readable `Error.Code`, safe `Detail`, optional field errors and central correlation ID lookup.

- [ ] **Step 3: Implement `IEndpoint` discovery and endpoint registration.**

Assembly scan for `IEndpoint`; instantiate and map via dependency injection, and register the discovery extension in `Program.cs`.

- [ ] **Step 4: Implement `ICurrentUser` from authenticated principal claims.**

Read `ClaimTypes.NameIdentifier`, return no identity for unauthenticated requests and never accept identity fields from request types.

- [ ] **Step 5: Verify common unit tests and build.**

Run `dotnet test tests/Unit/Unit.csproj --filter Common && dotnet build el.todo.slnx --no-restore`.
Expected: common tests pass and solution builds.

### Task 3: Add EF Core identity/application persistence and migrations

**Files:**
- Modify: `Directory.Packages.props`
- Modify: `src/Api/Api.csproj`
- Create: `src/Api/Infrastructure/Persistence/AppDbContext.cs`
- Create: `src/Api/Infrastructure/Persistence/TodoDbContextFactory.cs`
- Create: `src/Api/Infrastructure/Persistence/Configurations/TodoItemConfiguration.cs`
- Create: `src/Api/Infrastructure/Persistence/Configurations/UserSessionConfiguration.cs`
- Create: `src/Api/Infrastructure/Persistence/Migrations/`
- Create: `src/Api/Domain/Todos/TodoItem.cs`
- Create: `src/Api/Domain/Todos/TodoStatus.cs`
- Create: `src/Api/Domain/Todos/TodoPriority.cs`
- Create: `src/Api/Infrastructure/Identity/TodoIdentityUser.cs`
- Create: `src/Api/Infrastructure/Identity/UserSession.cs`
- Test: `tests/Unit/Domain/TodoItemTests.cs`
- Test: `tests/Integration/Fixtures/PostgresApiFixture.cs`

**Interfaces:**
- Produces: `TodoIdentityUser`, `UserSession`, and `TodoItem` EF entities/mappings in the initial migration.
- Produces: `TodoItem.Create(ownerId,title,description,priority,dueAt,now)`.
- Produces: `TodoItem.UpdateTitle`, `UpdateDescription`, `UpdatePriority`, `UpdateDueAt`, `Start`, `Complete`, `Reopen`, `Archive`, `SoftDelete`, `Restore`.

- [ ] **Step 1: Write todo entity invariant tests first.**

Cover title length, required owner, illegal completed edit, complete once, reopen completed only, soft-delete/restore, restore retention and 30-day expiry.

- [ ] **Step 2: Implement todo domain entity and enums.**

Keep all public state mutation in entity methods; map enum values as text and expose a concurrency version property.

- [ ] **Step 3: Configure `AppDbContext` and persistence entities.**

Use PostgreSQL, `app` schema, snake_case conventions and the global soft-delete filter. Add only the EF design-time and naming-convention package references needed for migrations and snake_case model mapping, using centralized package versions compatible with the existing .NET 11 EF/Npgsql packages. Base `AppDbContext` on ASP.NET Identity's `IdentityDbContext<TodoIdentityUser, IdentityRole<Guid>, Guid>`. Configure `TodoIdentityUser`, `UserSession` and `TodoItem`; register `AppDbContext` with the configured PostgreSQL connection string in `Program.cs`. Authentication store/cookie registration is owned by Task 4.

- [ ] **Step 4: Create initial migration.**

Include Identity tables, `user_sessions`, `todo_items`, indexes and soft-delete/concurrency columns.

- [ ] **Step 5: Add PostgreSQL Testcontainers fixture.**

Start a real PostgreSQL container, apply migrations, and reset database state per test collection.

- [ ] **Step 6: Verify unit and fixture tests.**

Run `dotnet test tests/Unit/Unit.csproj --filter TodoItem && dotnet test tests/Integration/Integration.csproj --filter PostgresFixtureSmoke`.
Expected: invariant tests pass and fixture exposes a migrated PostgreSQL database.

### Task 4: Implement Identity vertical slices

**Files:**
- Create: `src/Api/Features/Identity/RegisterUser/RegisterUser.cs`
- Create: `src/Api/Features/Identity/ConfirmEmail/ConfirmEmail.cs`
- Create: `src/Api/Features/Identity/Login/Login.cs`
- Create: `src/Api/Features/Identity/Logout/Logout.cs`
- Create: `src/Api/Features/Identity/RequestPasswordReset/RequestPasswordReset.cs`
- Create: `src/Api/Features/Identity/ResetPassword/ResetPassword.cs`
- Create: `src/Api/Features/Identity/ChangePassword/ChangePassword.cs`
- Create: `src/Api/Features/Identity/GetAntiforgeryToken/GetAntiforgeryToken.cs`
- Create: `src/Api/Services/Identity/IIdentityEmailSender.cs`
- Create: `src/Api/Infrastructure/Identity/LoggingIdentityEmailSender.cs`
- Create: `src/Api/Features/Identity/GetCurrentUser/GetCurrentUser.cs`
- Modify: `global.json`
- Test: `tests/Unit/Features/Identity/*Tests.cs`
- Test: `tests/Integration/Features/Identity/*Tests.cs`

**Interfaces:**
- Produces: `POST /api/v1/auth/register`, `/api/v1/auth/confirm-email`, `/api/v1/auth/login`, `/api/v1/auth/logout`, `/api/v1/auth/forgot-password`, `/api/v1/auth/reset-password`, `PUT /api/v1/me/password`, `GET /api/v1/me`, and `GET /api/v1/auth/antiforgery`, matching the TTD v2 API catalogue.
- Produces: cookie `__Host-todo.auth` and session row validation.
- Produces: `IIdentityEmailSender.SendConfirmationAsync` and `SendPasswordResetAsync`; integration tests replace it with a capturing test implementation.

- [ ] **Step 1: Configure the xUnit v3 test runner and write failing Identity tests.**

Add `"test": { "runner": "Microsoft.Testing.Platform" }` to `global.json`, then write registration, login, password, current-user and antiforgery integration tests. This is test-runner configuration required for .NET 11 `dotnet test`, not a production behavior change. Run the new tests and confirm they fail for the missing Identity slices.

Assert success, duplicate email, invalid credentials, lockout after five failures, email confirmation, reset, password change, current-user and antiforgery behavior; a capturing test email sender supplies confirmation/reset tokens without exposing them through production endpoints.

- [ ] **Step 2: Implement Identity configuration.**

Configure minimum password length 12 with no composition rules, five-attempt lockout for 15 minutes, and auth rate limit 5 requests/minute per IP+email. Use the `__Host-todo.auth` HttpOnly, Secure, SameSite=Lax cookie; persistent sessions slide for 14 days and non-persistent sessions expire after 12 hours. Configure antiforgery with the `X-XSRF-TOKEN` header; `GET /api/v1/auth/antiforgery` returns `{ "token": "..." }`. Authenticated state-changing requests without the token return 400; anonymous authentication endpoints remain anonymous. Configure secure token providers. Register Identity stores and cookie authentication in `Program.cs`. Login and password-reset responses must not disclose whether an email exists; rate-limit responses include `Retry-After`.

- [ ] **Step 3: Implement one slice file per use case.**

Each static class nests `Request`, `Response`, `Validator`, `Endpoint` and `Handler`; anonymous auth endpoints use explicit `AllowAnonymous`. Implement `GET /api/v1/me` for the authenticated current-user response, `GET /api/v1/auth/antiforgery` to issue the CSRF token, and `PUT /api/v1/me/password` for password changes.

The logging email sender must never log email addresses, tokens, passwords or message bodies.

- [ ] **Step 4: Write session validation and logout behavior.**

Create `user_sessions` for login, revoke on logout, and reject revoked sid claims.

- [ ] **Step 5: Verify Identity tests.**

Run `dotnet test tests/Unit/Unit.csproj --filter Identity && dotnet test tests/Integration/Integration.csproj --filter Identity`.
Expected: unit and HTTP integration tests pass.

### Task 5: Implement personal todo CRUD/list vertical slices

**Files:**
- Create: `src/Api/Features/Todos/CreateTodo/CreateTodo.cs`
- Create: `src/Api/Features/Todos/GetTodos/GetTodos.cs`
- Create: `src/Api/Features/Todos/GetTodo/GetTodo.cs`
- Create: `src/Api/Features/Todos/UpdateTodo/UpdateTodo.cs`
- Create: `src/Api/Services/ITodoAccess.cs`
- Create: `src/Api/Infrastructure/Security/TodoAccess.cs`
- Test: `tests/Integration/Features/Todos/CreateTodoTests.cs`
- Test: `tests/Integration/Features/Todos/GetTodosTests.cs`
- Test: `tests/Integration/Features/Todos/GetTodoTests.cs`
- Test: `tests/Integration/Features/Todos/UpdateTodoTests.cs`

**Interfaces:**
- Produces: `POST /api/v1/todos`, `GET /api/v1/todos`, `GET /api/v1/todos/{id}`, `PATCH /api/v1/todos/{id}`.
- Produces: `AccessDecision` values `Allowed`, `Hidden`, `Denied`.

- [ ] **Step 1: Write failing HTTP slice tests.**

Cover create/list/detail/update, title length 1–200, description length 0–10,000, other field validation, another-user 404, stale ETag 409 and missing If-Match 400.

- [ ] **Step 2: Implement `ITodoAccess` personal visibility rules.**

Owner-only access for personal todo scope: hidden resources return 404 before forbidden checks.

- [ ] **Step 3: Implement CreateTodo and GetTodos.**

Create uses the current user, 201 response and Location; list uses projected queries, filters, deterministic sort and `pageSize ≤ 100`.

- [ ] **Step 4: Implement GetTodo and UpdateTodo.**

Detail returns ETag; update requires `If-Match`, applies merge-patch semantics and returns the updated ETag. PATCH status may move only between `Pending` and `InProgress`; requesting `Completed` returns 400 `use_complete_endpoint`, while status changes from an already-completed todo return 409 `invalid_state_transition`. Use the dedicated reopen endpoint to leave `Completed`.

- [ ] **Step 5: Verify todo CRUD integration tests.**

Run `dotnet test tests/Integration/Integration.csproj --filter Todos`.
Expected: create, list, detail and update tests pass.

### Task 6: Implement todo completion, reopen, delete and restore

**Files:**
- Create: `src/Api/Features/Todos/CompleteTodo/CompleteTodo.cs`
- Create: `src/Api/Features/Todos/ReopenTodo/ReopenTodo.cs`
- Create: `src/Api/Features/Todos/DeleteTodo/DeleteTodo.cs`
- Create: `src/Api/Features/Todos/RestoreTodo/RestoreTodo.cs`
- Test: `tests/Integration/Features/Todos/CompleteTodoTests.cs`
- Test: `tests/Integration/Features/Todos/ReopenTodoTests.cs`
- Test: `tests/Integration/Features/Todos/DeleteRestoreTodoTests.cs`

**Interfaces:**
- Produces: `POST /complete`, `POST /reopen`, `DELETE /{id}`, `POST /{id}/restore`.

- [ ] **Step 1: Write state-transition HTTP tests.**

Assert complete is idempotent, reopen completed only, delete is idempotent, restore at the exact 30-day boundary succeeds, restore just after 30 days returns 410, and another-user access remains 404.

- [ ] **Step 2: Implement transition handlers.**

Entity methods own legal transitions and return whether state changed; handlers persist once and return 200/204 as appropriate.

- [ ] **Step 3: Implement soft-delete and restore handlers.**

Soft delete writes deleted metadata and sets a retention expiry derived from `TimeProvider`; restore rejects expired deletion with 410.

- [ ] **Step 4: Verify state-transition integration tests.**

Run `dotnet test tests/Integration/Integration.csproj --filter TodoLifecycle`.
Expected: complete, reopen, delete and restore tests pass.

### Task 7: Add architecture and security tests

**Files:**
- Create: `tests/Architecture/VerticalSliceArchitectureTests.cs`
- Create: `tests/Integration/Security/AuthorizationSweepTests.cs`
- Create: `tests/Integration/Security/CsrfTests.cs`
- Create: `tests/Integration/Security/LogLeakTests.cs`
- Create: `src/Api/Common/Http/CorrelationIdMiddleware.cs`
- Modify: `tests/Architecture/Architecture.csproj`
- Modify: `src/Api/Program.cs`

**Interfaces:**
- Produces: architecture test suite enforcing AT-01 through AT-09.
- Produces: correlation and security headers for all endpoints.

- [ ] **Step 1: Write architecture tests.**

Enforce AT-01 through AT-09: slice isolation (same-area `_Shared` allowed); `Common`, `Domain`, `Services` and `Infrastructure` do not reference `Features`; `Domain` does not reference EF Core, ASP.NET Core or Infrastructure; each endpoint declares authorization or anonymous access; no `DateTime.Now`, `DateTime.UtcNow` or `DateTimeOffset.UtcNow`; request records contain no actor/owner/user identity fields; `IgnoreQueryFilters()` appears only in allow-listed lifecycle slices; entities have no public setters; and the DI container validates without constructor cycles.

- [ ] **Step 2: Write security tests.**

Cover missing-antiforgery rejection for authenticated state-changing routes, role-less cross-user todo 404 across the personal todo lifecycle, no password/token/email text in logs, and session revocation. Explicitly anonymous Identity endpoints are exempt from antiforgery per the approved design.

Mark each security integration test class with xUnit v3 trait `[Trait("Category", "Security")]` so the focused MTP run can select it.

- [ ] **Step 3: Implement missing security middleware/configuration.**

Add `X-Correlation-Id` equal to the trace ID and problem-details correlation ID, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, and HSTS outside Development. Preserve the existing cookie policy and validate antiforgery before authenticated mutations.

- [ ] **Step 4: Verify architecture/security tests.**

Run architecture tests with `dotnet test --project tests/Architecture/Architecture.csproj`. Run security integration tests with `DOCKER_HOST=unix:///run/user/<uid>/podman/podman.sock dotnet test --project tests/Integration/Integration.csproj --filter-trait Category=Security` (SDK 11 / xUnit v3 / Microsoft.Testing.Platform).
Expected: all architecture and security tests pass.

### Task 8: Add critical Playwright E2E journeys and documentation

**Files:**
- Create: `tests/E2E/playwright.config.ts`
- Create: `tests/E2E/package.json`
- Create: `tests/E2E/package-lock.json`
- Create: `tests/E2E/tsconfig.json`
- Create: `tests/E2E/tests/identity-todos.spec.ts`
- Create: `src/Api/Infrastructure/Identity/E2EFileIdentityEmailSender.cs`
- Modify: `src/Api/Program.cs`
- Modify: `src/AppHost/AppHost.cs`
- Modify: `Api.http`
- Create: `README.md`
- Modify: `.gitignore`

**Interfaces:**
- Produces: Playwright API journeys for register/login and todo lifecycle against a running API process at `https://localhost:7141`; current-user verification uses `GET /api/v1/me`.
- Produces: local run and Testcontainers commands.
- E2E email bridge: the Playwright runner sets `TODO_E2E_EMAIL_CAPTURE_PATH`; AppHost forwards it as `IdentityEmailCapture__Path` and selects API environment `E2E` only when the path is set. JSONL records have `type` (`confirmation` or `passwordReset`), `email`, and `token` fields.

- [ ] **Step 1: Add the Playwright configuration and failing journeys.**

Configure a strict, no-emit TypeScript project with `@playwright/test`, TypeScript, and Node types. Configure Playwright `APIRequestContext` with base URL `https://localhost:7141`, `ignoreHTTPSErrors: true`, and a web server that starts the Aspire AppHost/API with PostgreSQL. The runner creates a private per-run directory under `tests/E2E/.e2e-capture/` and a JSONL file, sets `TODO_E2E_EMAIL_CAPTURE_PATH`, and removes only that owned per-run directory during teardown. Validate any worker-reload path marker against the canonical capture root before using or deleting it; reject paths outside the root. AppHost forwards the capture path as `IdentityEmailCapture__Path` and sets the API environment to `E2E` only when configured; API startup fails in `E2E` without a capture path. `E2EFileIdentityEmailSender` writes one JSONL record per message with `type`, `email`, and `token`; only this explicit environment uses it, while Development/Production keep the secret-free logging sender. Do not add a test-only HTTP endpoint, log tokens, or add browser/UI or axe-core checks.

- [ ] **Step 2: Implement register/login E2E journey.**

Register, confirm using the captured test email token, login and verify `GET /api/v1/me`.

- [ ] **Step 3: Implement personal todo lifecycle journey.**

Get an antiforgery token from `GET /api/v1/auth/antiforgery`, then create, update, complete, reopen, delete and restore a todo through the running HTTPS API, sending the cookie and `X-XSRF-TOKEN` header on each authenticated mutation.

- [ ] **Step 4: Add developer setup documentation.**

Document Podman socket activation, `DOCKER_HOST=unix:///run/user/<uid>/podman/podman.sock`, PostgreSQL Testcontainers, migrations, AppHost startup and test commands; remove weather/sample references.

- [ ] **Step 5: Run full verification.**

Run `npm ci --prefix tests/E2E`, `npm run typecheck --prefix tests/E2E`, then `DOCKER_HOST=unix:///run/user/<uid>/podman/podman.sock npm test --prefix tests/E2E`; run .NET tests with `dotnet test --solution el.todo.slnx`, then `dotnet build el.todo.slnx --no-restore`.
Expected: Playwright API journeys pass against the Aspire AppHost using Podman-backed PostgreSQL; unit, integration and architecture tests pass; no generated build artifacts are tracked.
