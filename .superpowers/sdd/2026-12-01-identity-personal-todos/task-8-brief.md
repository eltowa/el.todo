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
