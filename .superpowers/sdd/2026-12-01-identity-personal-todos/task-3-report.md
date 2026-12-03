# Task 3 Report

## Summary

Implemented Task 3 persistence and domain work in the shared repository:

- Added `TodoStatus`, `TodoPriority`, and the `TodoItem` aggregate with title/description validation, owner/priority/due state, lifecycle methods, soft-delete/restore metadata, and the public `xmin`-mapped `Version` concurrency property.
- Added `TodoIdentityUser`, `UserSession`, `AppDbContext`, the design-time context factory, snake_case naming integration, and EF configurations.
- Registered `AppDbContext` against the configured `todo-db` PostgreSQL connection string in `Program.cs`. Identity store/cookie registration was not added.
- Generated the initial PostgreSQL migration containing Identity tables, `app.user_sessions`, `app.todo_items`, enum text columns, todo/user foreign keys, check constraints, indexes, soft-delete fields, and `xmin`.
- Added the Testcontainers/PostgreSQL fixture and smoke test with migration application and Respawn database reset support.

## TDD Evidence

### RED

Command:

```text
dotnet test tests/Unit/Unit.csproj --filter TodoItem
```

The final RED cycle used the repository's Microsoft Testing Platform configuration and failed at compilation because `Api.Domain.Todos.TodoItem` and `TodoStatus` did not exist. The test-first source was present under `tests/Unit/Domain/TodoItemTests.cs` before production entity implementation.

### GREEN

Command:

```text
dotnet test tests/Unit/Unit.csproj --filter TodoItem
```

Relevant output:

```text
Running tests from .../tests/Unit/bin/Debug/net11.0/Unit.dll (net11.0|x64)
.../Unit.dll passed [+11/x0/?0] (1s 981ms)
Test run summary: Passed!
  total: 11
  failed: 0
  succeeded: 11
  skipped: 0
  duration: 2s 349ms
```

## Verification

- `dotnet build el.todo.slnx --no-restore`: succeeded with 0 warnings and 0 errors.
- `dotnet ef migrations add InitialIdentityAndTodos ...`: succeeded and produced migration/snapshot files.
- `dotnet test tests/Integration/Integration.csproj --filter PostgresFixtureSmoke`: compiled after fixture fixes, but could not start because Docker/Testcontainers had no Docker daemon; the command failed with `DockerUnavailableException`/`Failed to connect to unix:///var/run/docker.sock`.
- Final migration regeneration succeeded and was followed by a successful solution build.

## Fix Evidence

- Added stable .NET 11 package versions (`11.0.0`) for EF Core, Npgsql, Identity EF, design, and naming conventions after the first implementation attempt resolved an incompatible mixed RC/stable dependency graph and reported package downgrade warnings.
- The initial implementation used `varchar(64)` for `UserSession.IpAddress`; Round 1 corrected it to nullable `IPAddress`/PostgreSQL `inet` in the entity, EF configuration, migration, and snapshot.
- Updated Respawn usage to pass `NpgsqlConnection` objects rather than connection strings, matching the installed Respawn API.
- Enabled the repository's Microsoft Testing Platform runner for `dotnet test` while recording and running the exact focused test commands.
- Added todo-to-user foreign keys for owner, completed-by, and deleted-by relationships during migration regeneration.

## Self-Review

The staged Task 3 delta is limited to the requested package manifest/project changes, domain and identity entities, persistence context/configurations/factory/migrations, Todo invariant tests, and PostgreSQL fixture/smoke test. It does not stage plans/specs/reports or prior implementation reports. Identity store/cookie registration is absent. API startup registers EF but does not migrate automatically.

The Todo model maps `Status` and `Priority` as text, uses a global `DeletedAt == null` filter, exposes private-set mutation state, and maps `Version` to PostgreSQL `xmin` as a concurrency token. Database checks cover title, description, status, priority, and completion timestamp consistency. Restore rejects deletion older than or exactly 30 days from the deletion timestamp.

## Concerns

- Docker is unavailable in the current environment, so the PostgreSQL Testcontainers smoke test could not execute end-to-end.
- The migration was generated/design-verified, but not applied to a live PostgreSQL server in this session because Docker is unavailable.

## Round 1 Fix Report

### Findings addressed

1. `UserSession.IpAddress` now uses nullable `System.Net.IPAddress` and explicitly maps to PostgreSQL `inet`. The regenerated migration and snapshot both use nullable `inet`.
2. The smoke test no longer assumes a timestamped migration ID. It compares all discovered migrations to all applied migrations, after fixture `MigrateAsync()` applies them, and checks the live `information_schema` column type is `inet`.
3. All custom state properties on `TodoIdentityUser` and `UserSession` now have private setters. Controlled creation and mutation are exposed through entity methods (`Create`, `UpdateProfile`, `Disable`, `RequestDeletion`, `MarkSeen`, and `Revoke`). `TodoIdentityUser` inherits public setters for ASP.NET Identity's built-in `IdentityUser<Guid>` properties; these are framework-owned and left public for Identity manager/store compatibility. EF Core can populate the custom properties via private setters.

### TDD Evidence

Added `tests/Unit/Infrastructure/UserSessionModelTests.cs` before changing the implementation.

RED command:

```text
dotnet test tests/Unit/Unit.csproj --filter UserSessionModel
```

Observed both intended failures:

```text
PersistenceEntitiesDoNotExposePublicSettersForTheirOwnState
TodoIdentityUser.DisplayName has a public setter.

IpAddressUsesPostgreSqlInetColumn
Expected: "inet"
Actual:   "character varying(64)"

total: 2, failed: 2
```

GREEN command:

```text
dotnet test tests/Unit/Unit.csproj --filter UserSessionModel
```

Result: 2 passed, 0 failed. The required focused todo command also passed:

```text
dotnet test tests/Unit/Unit.csproj --filter TodoItem
```

Result: 11 passed, 0 failed.

### Round 1 Verification

- `dotnet build el.todo.slnx --no-restore`: succeeded with 0 warnings and 0 errors; this confirms the updated integration project compiles.
- Exact smoke command:

```text
dotnet test tests/Integration/Integration.csproj --filter PostgresFixtureSmoke
```

The test compiled, then could not start its PostgreSQL container because the environment has no Docker daemon: Testcontainers reported `DockerUnavailableException` and failed to connect to `unix:///var/run/docker.sock`.
- `dotnet ef migrations remove ... --force` followed by `dotnet ef migrations add InitialIdentityAndTodos ...` regenerated the migration; generated `ip_address` is nullable `inet`.

The round 1 code, tests, and generated migration are staged only at Task 3 source/test/package paths. This report remains unstaged.
