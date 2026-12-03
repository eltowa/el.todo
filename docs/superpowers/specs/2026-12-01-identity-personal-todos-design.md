# Identity and Personal Todos Design

## Intent

Build the first usable Release 1 slice: users can register, confirm email, sign in and manage a personal todo lifecycle. The implementation establishes the vertical-slice structure, persistence, security, test conventions and Aspire wiring used by later features.

## Goals

- Create a single deployable .NET 11 API in `src/Api`.
- Use ASP.NET Core Identity with first-party cookies and PostgreSQL persistence.
- Implement registration, email confirmation, login, logout, password reset and change password.
- Implement personal todo create, list/detail, update, complete, reopen, soft delete and restore.
- Use vertical slices: each use case owns its request, validation, handler, endpoint and response.
- Provide entity/unit, slice integration, architecture, security, and Playwright end-to-end coverage for critical journeys.
- Keep the API contract under `/api/v1` and RFC 9457 problem details.
- Use Aspire AppHost and Testcontainers for local and integration infrastructure.

## Non-goals

- Workspaces, assignments, comments, categories, tags, recurrence and reminders.
- External identity providers and passkeys.
- MFA and session/device management beyond the basic identity foundation.
- Frontend framework or UI implementation in this increment.
- Redis, a separate worker image, event infrastructure or read projections.

## Approaches

1. **Layered MVC/API project**: conventional controllers, repositories and shared services.
   Rejected because it conflicts with the approved v2 vertical-slice architecture and makes feature isolation harder.
2. **Separate domain, application and infrastructure projects**: clean-architecture boundaries.
   Rejected because the approved SAD requires one deployable application and feature-first organization.
3. **Vertical slices in one API project with EF Core**: selected.
   Each feature folder contains a static slice class and nested types. Shared technical code stays in `Common`, shared application capabilities stay in `Services`, and entities live in `Domain`.

## Constraints

- .NET 11, ASP.NET Core Minimal APIs, EF Core PostgreSQL, ASP.NET Core Identity.
- PostgreSQL is the system of record; integration tests use real PostgreSQL containers.
- Local Testcontainers uses Podman's Docker-compatible API through `DOCKER_HOST=unix:///run/user/<uid>/podman/podman.sock`.
- UUID v7 identifiers are generated in code.
- UTC `DateTimeOffset` timestamps; `Guid.CreateVersion7()` for ids.
- `TimeProvider` is injected; direct `DateTime.UtcNow`, `DateTime.Now` and `DateTimeOffset.UtcNow` are prohibited.
- Todos use soft delete and optimistic concurrency (`xmin`/ETag).
- Requests do not accept user or owner identity fields.
- State-changing endpoints require antiforgery and authorization unless explicitly anonymous.
- No secrets in source control or logs.
- RFC 9457 `application/problem+json` responses include stable `code` and `correlationId`.
- `SaveChangesAsync` occurs once per successful handler operation unless the handler is explicitly read-only.

## Structure

```text
src/Api/
  Common/
  Domain/
  Infrastructure/
  Services/
  Features/
    Identity/
      Register/
      ConfirmEmail/
      Login/
      Logout/
      RequestPasswordReset/
      ResetPassword/
      ChangePassword/
    Todos/
      CreateTodo/
      GetTodos/
      GetTodo/
      UpdateTodo/
      CompleteTodo/
      ReopenTodo/
      DeleteTodo/
      RestoreTodo/
tests/
  Unit/
  Integration/
  Architecture/
  E2E/
```

Slice folders are the unit of navigation and testing. Tests mirror feature names.

## Identity Design

- Use the ASP.NET Identity stores and cookie authentication.
- Store a session row per login and validate the sid/security stamp.
- Password minimum length is 12; account lockout is 5 failures for 15 minutes.
- Email confirmation, password reset and email-change tokens use Identity token providers.
- Confirmation and reset flows use log-only email delivery until a real provider is configured; logs never include email addresses, tokens, passwords or message bodies.
- Authentication endpoints allow anonymous access but apply IP/email rate limits.
- Authenticated state-changing endpoints require antiforgery.

## Todo Design

- Personal todos belong to the current user. `TodoItem` is the aggregate for lifecycle behavior.
- Allowed status transitions are `Pending`, `InProgress`, `Completed`. Completion and reopen are dedicated endpoints.
- `PATCH` updates title, description, priority, due date and status between `Pending` and `InProgress`.
- `GET /todos` supports search, priority/status/due filters, paging and deterministic sorting.
- Soft-delete and restore use a 30-day retention policy.
- Detail and mutation endpoints require `If-Match` only for mutation operations, except idempotent complete/reopen/delete calls.
- The current user is resolved from claims by `ICurrentUser`; it is never passed by the request.

## Persistence

- One PostgreSQL database and `app` schema.
- EF Core `AppDbContext` uses snake_case table/column conventions and enum text mappings.
- Migrations are separate from API startup and run through an AppHost migrator role or an explicit migration command.
- EF global query filters hide soft-deleted personal todos unless an allow-listed restore or retention slice disables them.
- Identity tables and app tables share the same database and migration context.
- Testcontainers starts PostgreSQL per test collection; database state is reset between slice tests.
- Rootless Podman is the local container runtime; CI may use any Docker-API-compatible runtime.

## API and Errors

- Minimal APIs discover `IEndpoint` implementations through assembly scanning.
- Routes use `/api/v1/...`.
- Every slice supplies endpoint metadata and all documented success/error statuses.
- Problem Details are mapped centrally from the shared `Result` contract.
- Hidden resources return 404; visible unauthorized resources return 403.

## Testing

- Entity unit tests cover todo lifecycle invariants and illegal transitions.
- Validator unit tests cover field limits and required values.
- Slice integration tests call HTTP endpoints against PostgreSQL and verify persisted state, headers and side effects.
- Architecture tests enforce slice isolation, dependency direction, authorization metadata, forbidden clock usage and entity setter rules.
- Playwright E2E tests cover registration/login and create/complete/reopen/delete/restore journeys.
- Integration tests include concurrency conflicts and stale ETags.

## Risk Controls

- Cookie and CSRF configuration is pinned in integration tests.
- Password and confirmation/reset token values never appear in logs.
- ETag/concurrency behavior is verified against PostgreSQL updates.
- OpenAPI is snapshot checked and type generation remains reproducible.
- Migrations are additive in this increment; destructive changes are not included.

## Left to the Builder

- Exact Razorless email templates.
- Test fixture database collection partitioning.
- Package versions within the .NET 11 ecosystem.
- Internal Playwright base URL discovery through AppHost.
