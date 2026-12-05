# Personal Todo API

A .NET 11 API for identity and personal todo management. PostgreSQL is used for persistence; the Aspire AppHost provisions the local PostgreSQL database, runs the EF Core migrator, starts the API, runs a Papercut SMTP sink for local email, and serves the Vue/Vite frontend.

## Solution structure

The API follows vertical slice architecture, and `Program.cs` is only a composition root:

- `src/Api/Program.cs` lists the setup steps; it holds no registration logic.
- `src/Api/Configurations/` holds the cross-cutting setup modules: `AddApiConfiguration`, `AddPersistence`, `AddApiSecurity`, `AddApiIdentity`, plus the request pipeline, startup preparation and endpoint mapping.
- `src/Api/Features/<Area>/` holds one folder per feature area. Each slice is a static class, and the area's DI registration lives beside it in `Features/<Area>/<Area>FeatureExtensions.cs`.
- Endpoints are Carter modules (`ApiModule`) mapped inside a v1 API version set; the interactive reference is served by Scalar at `/scalar/v1` in Development.
- Handlers and domain actions return `ErrorOr<T>`; validation failures are returned as a `ValidationProblemDetails` with one entry per field.
- `src/Api/Common`, `Domain`, `Services` and `Infrastructure` are the shared kernel; they never depend on `Features`.
- `tests/Architecture` enforces these boundaries.

## Prerequisites

- .NET SDK 11
- Node.js 20+ and npm
- Podman with its rootless API socket available for Testcontainers and Aspire
- `just` 1.59+

Activate the Podman socket for the current user, then point Docker-compatible clients at it:

```bash
systemctl --user enable --now podman.socket
export DOCKER_HOST="unix:///run/user/$(id -u)/podman/podman.sock"
```

The equivalent socket URL is `unix:///run/user/<uid>/podman/podman.sock`. Use the same `DOCKER_HOST` for Testcontainers tests and AppHost runs.

## Task CLI

Every task is a `just` recipe named `just <action> <target>`. Run `just` for the grouped catalog, `just tasks json` for the machine-readable catalog, or `just --show <action> <target>` to see the exact command behind a task. Every task carries a descriptor and a usage example in its `[doc(...)]`, shown by `just` and `just <action>`.

```bash
just doctor    # tool versions and Podman socket status
just setup     # restore .NET packages and install npm dependencies
just build api # build the .NET solution
just test unit # run the unit suite
just           # grouped task list
```

## Task reference

### Build

| Task | Description |
|------|-------------|
| `just build api` | Build the .NET solution and API |
| `just build web` | Type-check and build the Vue/Vite frontend |
| `just build all` | Build the API and the frontend |

### Publish

| Task | Description |
|------|-------------|
| `just publish api` | Publish the API and migrator into `build/api` and `build/migrator` |
| `just publish web` | Build the frontend into `build/web` |
| `just publish all` | Publish the API, migrator and frontend into `build/` |
| `just publish package` | Archive the published artifacts into `build/dist/*.tar.gz` |
| `just publish compose` | Generate the Aspire Docker Compose deployment into `build/compose` |
| `just publish clean` | Remove the `build/` output |

### Test

| Task | Description |
|------|-------------|
| `just test unit` | Run the backend unit tests |
| `just test architecture` | Run the architecture tests |
| `just test integration` | Run the integration tests via Testcontainers; needs `DOCKER_HOST` |
| `just test api` | Run the API unit, architecture and integration suites |
| `just test web` | Run the frontend unit tests |
| `just test e2e` | Run the .NET Playwright API suite against the AppHost |
| `just test all` | Run every suite: .NET, frontend and Playwright |

All .NET test projects are xunit.v3 executables running on
Microsoft.Testing.Platform (MTP), selected by `global.json` and
`tests/Directory.Build.props`. `just` invokes the native runner with
`dotnet test --project`; coverage uses the MTP code-coverage extension
(`--coverage --coverage-output-format cobertura`). xunit.v3 MTP filters use
`--filter-class`, `--filter-method`, `--filter-namespace` or `--filter-trait`.

### Run

| Task | Description |
|------|-------------|
| `just run api` | Run the Aspire AppHost (database, migrator, API, web, Papercut) |
| `just run containers-aspire` | Run the API and migrator as containers through Aspire |
| `just run containers` | Run the Docker Compose stack (postgres, Papercut, migrator, API, web) |
| `just run web` | Start the Vite dev server on its own |

### Typecheck

| Task | Description |
|------|-------------|
| `just typecheck web` | Type-check the Vue/Vite frontend |
| `just typecheck all` | Type-check the frontend |

### Lint

| Task | Description |
|------|-------------|
| `just lint api` | Check .NET formatting without changing files |
| `just lint web` | Lint the frontend with ESLint |
| `just lint just` | Check the justfiles are formatted |
| `just lint all` | Lint every workspace |

### Audit

| Task | Description |
|------|-------------|
| `just audit dependencies` | Scan .NET and npm dependencies for known vulnerabilities |
| `just audit` | List the dependency audit tasks |

### Format

| Task | Description |
|------|-------------|
| `just format api` | Format .NET code with `dotnet format` |
| `just format web` | Format the frontend with Prettier |
| `just format just` | Format the justfiles |
| `just format all` | Format every workspace |

### Coverage

| Task | Description |
|------|-------------|
| `just coverage api` | Backend unit and integration coverage with thresholds |
| `just coverage web` | Frontend coverage gate |
| `just coverage e2e` | Run the Playwright suite under `dotnet-coverage` |
| `just coverage all` | Run every coverage gate, including Playwright |

### Migrate

| Task | Description |
|------|-------------|
| `just migrate up` | Apply migrations to a local PostgreSQL database |
| `just migrate add <Name>` | Create a migration |
| `just migrate list` | List applied and pending migrations |
| `just migrate pending` | Fail when the model snapshot has uncommitted changes |

### CI

| Task | Description |
|------|-------------|
| `just ci pr` | Fast gate: build, unit/architecture tests, typechecks and lint |
| `just ci main` | Main gate: `pr` plus backend and web coverage |
| `just ci full` | Full gate: `pr` plus backend, web and Playwright coverage |

### Utilities

| Task | Description |
|------|-------------|
| `just` | Show the task catalog with descriptors and examples |
| `just tasks json` | Print the task catalog; pass `json` for the agent view |
| `just setup` | Restore .NET packages and install npm dependencies |
| `just doctor` | Report tool versions and the Podman socket status |
| `just clean` | Remove build and coverage artifacts |

## Linting and formatting

- .NET: `dotnet format` against `.editorconfig` — `just lint api`, `just format api`.
- Frontend: ESLint (`web/eslint.config.js`) and Prettier (`web/.prettierrc.json`).
- E2E: the Playwright suite is a .NET project (`tests/E2E`), covered by `dotnet format` and `dotnet test`.
- Justfiles: `just --fmt` — `just lint just`, `just format just`.

`just lint all` checks every workspace and runs inside the `just ci pr` gate; `just format all` rewrites files in place.

## Run locally

Start the Aspire AppHost and its resources:

```bash
just run api
```

The AppHost starts PostgreSQL with a `todo-db` database, runs `src/Migrator` to apply EF Core migrations, then starts the API. The API's HTTPS endpoint is `https://localhost:7141`. The development certificate must be trusted by local clients. The Aspire dashboard lists the web frontend endpoint (Vite) and the Papercut SMTP console; registration and notification emails are delivered to Papercut instead of requiring a host SMTP server.

When running the API directly without the AppHost, install the EF tool and apply migrations first:

```bash
dotnet tool install --global dotnet-ef
just migrate up
```

`just migrate add <Name>` creates a migration, and `just migrate pending` fails when the model snapshot has uncommitted changes.

The isolated E2E environment applies migrations to its fresh database on API startup as well as through the migrator.

## Containers

The repository ships container definitions for the API, the migrator and the frontend:

| File | Purpose |
|------|---------|
| `Dockerfile` | Builds the API and the EF Core migrator into one image (`/app`, `/app/migrator`) |
| `Dockerfile.web` | Builds the Vue/Vite SPA and serves it with nginx, reverse-proxying `/api` to the API over HTTPS |
| `docker-compose.yml` | Runs postgres, Papercut SMTP, the migrator, the API and the web frontend |
| `.dockerignore` / `.env.example` | Build-context exclusions and compose overrides |

Run the whole stack:

```bash
just run containers          # docker compose up --build
```

Then open `https://localhost:8443` (accept the self-signed certificate); the Papercut SMTP UI is at `http://localhost:37408`. `docker compose down -v` stops the stack and removes the database volume. Copy `.env.example` to `.env` to override the database credentials or ports.

### Aspire Docker features

The AppHost registers a Docker Compose compute environment, so `aspire publish` renders the whole application as a Compose deployment plus `.env`:

```bash
just publish compose         # aspire publish, output in build/compose
```

Two local hosting options are available:

- `just run api` (default) runs the API and migrator as `dotnet` projects for fast iteration.
- `just run containers-aspire` (or `Hosting:Containers=true`) builds and runs the API and migrator from `Dockerfile`, so the exact image CI publishes can be smoke-tested through the Aspire dashboard.

## Security

The API follows the OWASP Top 10 baseline; the full control-to-code map is in
[`docs/security/owasp-checklist.md`](docs/security/owasp-checklist.md).

- **Headers** — `SecurityHeadersMiddleware` sends `X-Content-Type-Options`,
  `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`, COOP/CORP,
  `X-Permitted-Cross-Domain-Policies`, and a locked-down CSP plus `no-store`
  caching on `/api` responses. `Server` is suppressed and HSTS is enabled outside
  Development. nginx adds the SPA equivalent, including HSTS and a CSP.
- **Tokens** — authentication is JWT-only: short-lived bearer access tokens plus
  rotating, opaque refresh tokens whose hashes live on the server-side session.
  Login, MFA and external-callback responses hand the tokens to the SPA, which
  keeps them in `localStorage` and sends `Authorization: Bearer …` on each call;
  `POST /api/v1/auth/refresh` rotates the refresh token. There is no CSRF/antiforgery
  requirement on state-changing API routes.
- **Errors** — `GlobalExceptionHandler` logs the exception server-side and returns
  a generic RFC 7807 document with the correlation id; stack traces and exception
  messages never reach the client.
- **Limits and access** — authentication, authorization and per-IP/per-email rate
  limits run in that order; Kestrel caps request bodies at 10 MB, header timeouts
  at 30 seconds and keeps TLS termination at the reverse proxy. There is no CORS
  middleware, so cross-origin callers receive no CORS permission.
- **Dependencies** — `just audit dependencies` scans .NET and npm packages; CI also
  runs it as a non-blocking dependency job. The production npm tree has no known
  vulnerabilities; the remaining moderate advisories are dev-only (the
  `@vue/test-utils → js-beautify → editorconfig/minimatch` chain) and the task
  fails only on high or critical findings.

## API examples

`src/Api/Api.http` contains HTTPS examples for registration, login, current-user lookup, refresh-token rotation, and todo creation. Authenticated requests send the access token as `Authorization: Bearer …`.

The interactive API reference is served by Scalar at `/scalar/v1` (Development only); the raw document is at `/openapi/v1.json`. Routes are versioned under `/api/v1` through `Asp.Versioning`.

## Playwright API E2E

The .NET Playwright suite (`tests/E2E`) exercises registration, email confirmation, login, `/api/v1/me`, and the todo create/update/complete/reopen/delete/restore lifecycle against the Aspire AppHost. It uses Playwright's API request context only, so no browser download or accessibility checks are required.

```bash
just setup
just test e2e
```

The fixture starts the Aspire AppHost when it is not already running; `just coverage e2e` starts it under `dotnet-coverage` and the suite reuses it so the report flushes on exit. The OpenAPI snapshot is validated by the integration suite (`OpenApiContractTests`), so there is no generated-type step to keep in sync.

The runner creates a private, per-run email-capture directory, passes its path to the API through AppHost, and removes it during teardown. The `E2E` API environment is selected only when that capture path is supplied; normal AppHost runs use Papercut SMTP for email, and Production keeps the secret-free logging sender.

## Continuous integration and delivery

Three GitHub Actions workflows mirror the local `just` gates:

| Workflow | Trigger | What it does |
|----------|---------|--------------|
| `.github/workflows/ci.yml` | Pull request | Runs `just ci pr` (build, unit/architecture tests, typechecks, lint) |
| `.github/workflows/ci.yml` | Push to `main`/`dev`, manual | Runs `just ci main` (integration tests and coverage gates) and a non-blocking dependency vulnerability scan |
| `.github/workflows/publish.yml` | Push to `main`, manual | Runs `just publish package`, uploads `build/dist/*.tar.gz` as artifacts and pushes `ghcr.io/<owner>/<repo>` |
| `.github/workflows/release.yml` | Tag `v*` | Publishes the artifacts, creates a GitHub Release with the archives attached, and pushes semver-tagged images |

`just publish package` is the single entry point the workflows call, so a release reproduces locally:

```bash
just publish package                       # writes build/api, build/migrator, build/web and build/dist/*.tar.gz
VERSION=1.2.0 just publish package         # stamps the assembly version
```

Create a release by pushing a semver tag; the release workflow attaches the archives from `build/dist` and publishes the container image with `major`, `major.minor`, `major.minor.patch` and `latest` tags:

```bash
git tag v1.2.0
git push origin v1.2.0
```

The container image (`Dockerfile`) builds the API and the EF Core migrator from the same source. The API is the default entry point; run the migrator as a one-off job before the API rolls out:

```bash
docker run --rm -e ConnectionStrings__todo-db="$CONNECTION_STRING" \
  ghcr.io/<owner>/<repo>:latest dotnet migrator/Migrator.dll
docker run --rm -p 8080:8080 -e ConnectionStrings__todo-db="$CONNECTION_STRING" \
  ghcr.io/<owner>/<repo>:latest
```

The image uses `ASPNETCORE_HTTP_PORTS=8080` and expects TLS termination and secrets to be supplied by the platform. Container images for GitHub Container Registry are pushed with the built-in `GITHUB_TOKEN`, so no extra secret is required when the repository allows package writes.

## Verification

```bash
just ci pr        # build, unit/architecture tests, web and E2E typechecks
just ci main      # pr plus the fast coverage gates (backend and web)
just ci full      # pr plus every coverage run, including Playwright
just coverage all # backend, frontend and Playwright coverage gates
just audit dependencies # known-vulnerable .NET and npm packages
```

Testcontainers starts PostgreSQL for the Integration tests, so ensure the rootless Podman socket is active and `DOCKER_HOST` is set; `just doctor` reports the socket status. Individual suites are available as `just test unit`, `just test architecture`, `just test integration`, `just test web`, and `just build api`.
