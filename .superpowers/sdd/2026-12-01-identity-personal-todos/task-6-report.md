# Task 6 — Todo Lifecycle

## Implemented

- Added personal todo lifecycle endpoints:
  - `POST /api/v1/todos/{id}/complete`
  - `POST /api/v1/todos/{id}/reopen`
  - `DELETE /api/v1/todos/{id}`
  - `POST /api/v1/todos/{id}/restore`
- Registered all four handlers in `Program.cs`.
- Reused `TodoItem.Complete`, `Reopen`, `SoftDelete`, and `Restore`.
- Reused `ITodoAccess` / `ICurrentUser` owner checks and existing RFC 9457 problem mappings.
- Preserved `X-XSRF-TOKEN` validation and injected `TimeProvider`.

## Lifecycle behavior

- Complete is idempotent; repeated completion does not change stored completion metadata or timestamps.
- Reopen is idempotent and changes only `Completed` to `Pending`.
- Delete is idempotent and soft-deletes with the current user and injected time.
- Restore is rejected with 409 `restore_not_deleted` when the todo is not deleted.
- Restore is rejected with 410 `retention_expired` only strictly after `DeletedAt + 30 days`.
- Restore succeeds at exactly `DeletedAt + 30 days`; restore succeeds with no deletion check at the boundary.
- Cross-user complete, reopen, delete, and restore return owner-only 404 `not_found`.

## Test-first evidence

### RED

Command:

```text
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --filter TodoLifecycle --no-restore
```

Result: exit code 8, failing lifecycle run before implementation. The first run did not contain implementation endpoints and was observed failing.

One subsequent implementation-stage run with the lifecycle filter was also observed failing with 4 errors before test serialization and relative-URI corrections.

### GREEN

Command:

```text
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --filter 'Category=TodoLifecycle' --no-restore --output normal
```

Exact summary:

```text
Test run summary: Passed!
  total: 9
  failed: 0
  succeeded: 9
```

Full Integration project:

```text
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --output normal
Test run summary: Passed!
  total: 32
  failed: 0
  succeeded: 32
```

Unit project:

```text
dotnet test tests/Unit/Unit.csproj --no-restore --output minimal
Test run summary: Passed!
  total: 31
  failed: 0
  succeeded: 31
  skipped: 0
```

Solution build:

```text
dotnet build el.todo.slnx --no-restore --nologo
```

Result: build completed successfully, with existing nullable/xUnit warnings only.

## Self-review

- Complete/reopen/delete/restore handlers perform owner checks before state mutation.
- `IgnoreQueryFilters` is used only for delete and restore because soft-deleted records need lifecycle access.
- Complete/reopen persist only when the entity reports state change.
- Delete persists only when soft deletion adds metadata.
- Restore disables the 30-day deletion only on success.
- The 30-day check is strictly `now > DeletedAt + 30 days`, making exact boundary success and one-tick-after failure.
- Antiforgery validation is performed before each state-changing handler.
- RFC 9457 problem details include `code` and `correlationId`.
- No workspace, activity, reminder, or unrelated feature was added.

## Git state

No commit was created. Task 6 implementation and test paths are staged. The controller ledger and unrelated repository files were not staged.
