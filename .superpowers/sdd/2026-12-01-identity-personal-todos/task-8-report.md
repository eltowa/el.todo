# Task 8 implementation report

## Result

Implemented the Playwright API-only identity and personal-todo journey, the explicit E2E email-capture bridge, and local development/Testcontainers documentation. No browser UI or axe checks, production test endpoint, or token logging was added. No commits were created.

## Changes

- Added the Playwright package, lockfile, strict no-emit TypeScript configuration, runner config, teardown, and one API journey.
- The runner creates a private per-run capture directory (`0700`) and JSONL file (`0600`) under `tests/E2E/.e2e-capture`, exports `TODO_E2E_EMAIL_CAPTURE_PATH`, and removes the run directory during global teardown. A runner-internal path marker preserves the same path when Playwright reloads its config in worker processes.
- Added `E2EFileIdentityEmailSender`, writing JSONL records with `type`, `email`, and `token`; confirmation and password-reset values are `confirmation` and `passwordReset`.
- AppHost forwards the capture path and selects API environment `E2E` only when that path is set. The API fails startup in `E2E` without `IdentityEmailCapture:Path`; Development and Production continue to use `LoggingIdentityEmailSender`.
- The isolated E2E API applies the existing migrations to its fresh database at startup, and AppHost waits for PostgreSQL readiness before starting the API.
- The journey registers, reads and confirms the captured token, logs in, verifies `GET /api/v1/me`, obtains the antiforgery token/cookie, and creates, updates, completes, reopens, deletes, and restores a todo. Each authenticated mutation explicitly sends the cookie and `X-XSRF-TOKEN`.
- Updated `README.md`, `.gitignore`, and `src/Api/Api.http` with HTTPS, Podman socket, migration, AppHost, Playwright, and .NET test instructions; no weather/sample references remain.

## TDD evidence

**RED — with the E2E email sender not yet wired:**

Command:

```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock npm test --prefix tests/E2E
```

Relevant output:

```text
✘  1 tests/identity-todos.spec.ts › registers and confirms a user, then exercises the personal todo lifecycle
Expected length: 1
Received length: 0
Received array: []
1 failed
```

This was the expected failure: registration succeeded, but no email confirmation record was captured.

**GREEN — after wiring the E2E sender and AppHost configuration:**

```bash
npm ci --prefix tests/E2E
npm run typecheck --prefix tests/E2E
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock npm test --prefix tests/E2E
```

Relevant output:

```text
added 6 packages, and audited 7 packages
found 0 vulnerabilities

> typecheck
> tsc --noEmit

Running 1 test using 1 worker
✓  1 tests/identity-todos.spec.ts › registers and confirms a user, then exercises the personal todo lifecycle
1 passed (13.3s)
```

## Verification

- `npm ci --prefix tests/E2E` — passed; lockfile install, 0 vulnerabilities.
- `npm run typecheck --prefix tests/E2E` — passed.
- Podman-backed Playwright API E2E — 1/1 passed.
- `dotnet test --project tests/Architecture/Architecture.csproj` — 9/9 passed.
- `DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test --project tests/Integration/Integration.csproj` — 40/40 passed.
- `dotnet test --project tests/Unit/Unit.csproj` — 31/31 passed.
- `dotnet build el.todo.slnx --no-restore` — passed, 0 warnings and 0 errors.
- Confirmed `ASPNETCORE_ENVIRONMENT=E2E DOTNET_ENVIRONMENT=E2E` without a capture path fails startup with `E2E requires IdentityEmailCapture:Path.`
- `git diff --check` is clean when CRLF is recognized for the existing CRLF-formatted AppHost source (`core.whitespace=cr-at-eol`).

## Notes

The Integration project emitted existing xUnit1051 cancellation-token analyzer warnings on its initial build; the full Integration suite passed. These warnings are unrelated to Task 8 and were not changed.

## Task 8 fix round 1

Hardened capture ownership and teardown:

- Added `capture-directory.ts` to define the canonical root from the real E2E config directory and create UUID-named direct-child run directories with private permissions.
- Config now reuses a worker-reload marker only when both the capture path and config-generated owner token are present and validated. Validation requires an absolute canonical `emails.jsonl` path directly inside the canonical root, a UUID run-directory name, real non-symlink directory/files, and an owner file matching the config-generated token. Incomplete or unsafe markers fail closed.
- Global teardown uses the same validation and recursively removes only that verified per-run child; it cannot delete the capture root or an outside directory.
- Added a focused regression proving the config marker validator and teardown reject an outside-root marker while the outside sentinel directory survives, plus a positive check that a valid owned run directory is removed.

**RED — before hardening:**

```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock npm test --prefix tests/E2E -- --grep "rejects outside capture markers"
```

Relevant output:

```text
✘  1 tests/capture-directory.spec.ts › rejects outside capture markers and preserves the outside sentinel directory
Error: expect(received).rejects.toThrow()
Received promise resolved instead of rejected
1 failed
```

**GREEN — focused ownership regression:**

```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock npm test --prefix tests/E2E -- --grep "capture"
```

```text
Running 2 tests using 1 worker
✓  rejects outside capture markers and preserves the outside sentinel directory
✓  removes a direct per-run capture directory owned by this config
2 passed (13.0s)
```

**Full E2E and typecheck after the fix:**

```bash
npm run typecheck --prefix tests/E2E
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock npm test --prefix tests/E2E
```

```text
> typecheck
> tsc --noEmit

Running 3 tests using 2 workers
✓  rejects outside capture markers and preserves the outside sentinel directory
✓  removes a direct per-run capture directory owned by this config
✓  registers and confirms a user, then exercises the personal todo lifecycle
3 passed (12.6s)
```
