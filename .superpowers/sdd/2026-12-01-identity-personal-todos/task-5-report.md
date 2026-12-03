# Task 5 Report

## Summary

Implemented the personal Todo create, list, detail, and PATCH slices under `/api/v1/todos`, plus owner-only access and xmin ETag concurrency behavior.

## RED Evidence

Command:

`DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --filter Todos`

After the test files were first added and before production implementation, the focused suite failed: 5 Todo integration tests failed because the Todo routes were absent / hosting could not infer Handler services. The initial compile also identified and resolved a test helper accessibility issue.

## GREEN Evidence

Focused Todo command:

`DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --filter Todos`

Final result: 6 passed, 0 failed.

Full Podman Integration command:

`DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj`

Result: 13 passed, 0 failed.

Unit command:

`dotnet test tests/Unit/Unit.csproj`

Result: 29 passed, 0 failed.

Build command:

`dotnet build el.todo.slnx --no-restore`

Result: build succeeded with 0 warnings and 0 errors.

## API and Security Review

- Personal ownership is obtained only from `ICurrentUser`; create never accepts owner identity.
- `ITodoAccess` hides another user's resource as `404` rather than exposing authorization details.
- Create and update require authorization and the established `X-XSRF-TOKEN` antiforgery header.
- Detail and update expose `W/"<xmin>"` ETags.
- Update requires `If-Match`; missing header returns 400 `if_match_required`, stale versions return 409 `concurrency_conflict`.
- List is owner-filtered and projected, supports search, priority, status, due ranges/exact due, sorting with `id` tiebreakers, offset paging, and rejects `pageSize > 100`.
- Validation covers title 1–200 and description 0–10,000, including adjacent 201 and 10,001-character integration cases.
- Merge-patch behavior supports description/due clearing; status is limited to personal Pending/InProgress behavior and completion uses the dedicated-slice boundary.

## Concerns

- No open implementation concerns identified.

## Fix Round 1

### RED Evidence

- `dotnet test tests/Unit/Unit.csproj --filter TodoItemTests`
  - Failed to compile as expected because `TodoItem.UpdateStatusForPatch` did not exist.
- `DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --filter Todos`
  - 4 new integration behaviors failed: numeric/out-of-range create enums, invalid list enum filters, title-null acceptance, and numeric/status update validation.

### GREEN Evidence

- Focused: `DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --filter Todos`
  - `12` passed, `0` failed.
- Full Podman Integration:
  - `DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj`
  - `19` passed, `0` failed.
- Unit: `dotnet test tests/Unit/Unit.csproj`
  - `31` passed, `0` failed.
- Build: `dotnet build el.todo.slnx --no-restore`
  - Succeeded with `0` warnings and `0` errors.

### Covering Tests

- `UpdateTodoTests`: title null 400, description/due null clearing, numeric priority/status 400, Completed/status boundary 400, `InProgress -> Pending`, and concurrent same-ETag one `200`/one `409`.
- `CreateTodoTests`: numeric and out-of-range priority JSON 400.
- `GetTodosTests`: invalid priority/status enum filter values 400.
- `TodoItemTests`: explicit PATCH status transitions: `InProgress -> Pending` succeeds and transitions involving `Completed` are rejected.

## Fix Round 2

### RED Evidence

Command:

`DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --filter "PatchRequestingCompletedFromEditableStatus|PatchFromCompletedTodoToAnotherStatus"`

The first RED run failed because the completed-source test attempted to derive the todo ID through `Uri.Segments` on a relative `Location` URI. After correcting test URI parsing, the status-boundary tests passed; no production behavior change was needed for the HTTP contract beyond retaining the existing target/status mapping.

### GREEN Evidence

Command:

`DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --filter Todos`

Output:

`Test run summary: Passed!`

`total: 16`

`failed: 0`

`succeeded: 16`

Build command:

`dotnet build el.todo.slnx --no-restore`

Output:

`Build succeeded.`

`0 Warning(s)`

`0 Error(s)`

### HTTP Contract Coverage

- `PatchRequestingCompletedFromEditableStatus` theory: Pending/InProgress sources requesting target `Completed` receive `400 use_complete_endpoint`.
- `PatchFromCompletedTodoToAnotherStatus` theory: a current `Completed` todo requested to Pending/InProgress receives `409 invalid_state_transition`.
