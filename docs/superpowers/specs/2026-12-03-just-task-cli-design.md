# Just Task CLI Design

Date: 2026-12-03
Status: Approved

## Intent

Give this polyglot monorepo one discoverable command-line surface for every
task, usable by humans and agents, without a pile of shell wrappers. The repo
mixes .NET, Node/Vue, Playwright, Python and Bash; today the commands live in
README prose and `scripts/`.

## Goals

- One entry point: `just`, with namespaced per-workspace modules.
- Every task has a stable name and a one-line description in `just --list`.
- The exact command behind a task is inspectable with `just --show`.
- Agents get a machine-readable catalog with `just tasks --json`.
- CI/CD stages, coverage and E2E coverage are first-class commands.
- Shell wrappers only where a task is genuinely complex.

## Non-goals

- No caching, affected-project graph, or remote build (no Nx/Turborepo clone).
- No provider-specific CI workflow in this pass; any CI can call `just ci ...`.
- No application behaviour changes.

## Approaches

- **A. Single root `justfile`.** Simple, but mixes every workspace in one file.
- **B. `just` modules per workspace.** Mirrors monorepo boundaries and keeps
  each workspace's tasks together.
- **C. Root `justfile` over wrapper scripts.** Maximum traceability, but
  duplicates commands and produces more scripts than tasks.

**Chosen: B + C hybrid.** Modules per workspace, with wrapper scripts reserved
for complex flows only. The existing `scripts/coverage.sh` and
`scripts/coverage-e2e.sh` are deleted and their orchestration moves into
recipes. `scripts/coverage.py` stays as the single helper because it contains
real logic (cobertura merge and threshold math), not orchestration.

## Layout

```
justfile
tasks/api.just
tasks/web.just
tasks/e2e.just
tasks/db.just
tasks/ci.just
scripts/coverage.py
AGENTS.md
README.md
```

Module files use `set working-directory := '..'` so paths stay root-relative.

## Task surface

- Root: `just` (grouped list), `just tasks [--json]`, `just setup`,
  `just doctor`, `just run`, `just build`, `just test`, `just coverage`,
  `just ci`, `just clean`.
- `just api build | test | test-unit | test-integration | test-architecture | format`
- `just web install | dev | build | typecheck | test | coverage`
- `just e2e install | typecheck | types | test | coverage`
- `just db migrate | add | list`
- `just ci pr | main | full | coverage | e2e`

CI stages:

- `ci pr`: build + unit/architecture tests + web/e2e typecheck.
- `ci main`: `pr` + integration tests + coverage gates.
- `ci full`: `main` + Playwright + E2E coverage.

## Rules

- A recipe that fits in a few lines calls the underlying command directly; no
  wrapper file.
- A complex recipe (E2E coverage orchestration) may be a shebang recipe inside
  its module; it still counts as part of the CLI.
- `DOCKER_HOST` is respected when set. `just doctor` reports the podman socket
  and tool versions rather than mutating the environment.
- Each recipe starts with a `#` doc line. Module headers cite the README section
  or old script they replace.

## Traceability

- Humans: `just --list`, grouped by module; `just --show <module> <recipe>`.
- Agents: `just tasks --json` (wraps `just --dump --dump-format json`, which
  includes `doc`, `source` and `body`).
- `AGENTS.md` states the contract: discover with `just --list`, inspect with
  `just --show`, run `just ci pr` before handing work back, never bypass the
  CLI with ad-hoc commands.

## Left to the builder

- Exact recipe wording, grouping and shell quoting.
- Whether `coverage.py` is renamed or left in place.
- README rewrite that replaces the command blocks with `just` commands.

## Amendment 2026-12-03: action-first grouping

The CLI was inverted from workspace-first modules (`just api build`) to
action-first: top-level recipes are actions and the workspace or scope is the
recipe name (`just build api`, `just test unit`). `db` became `migrate`
(`just migrate up | add <Name> | list | pending`). Each action module keeps a
`default` recipe so `just build` lists its targets instead of silently running
one. The `types` regeneration moved to a root `just types` recipe. CI bodies
call the new verbs; `ci main` runs `coverage api` + `coverage web`, and
`ci full` runs `coverage all`.

## Amendment 2026-12-03: descriptors and examples

Every recipe now carries a `[doc('Descriptor. Example: just <action> <target>')]`
attribute instead of a bare `#` comment, so `just`, `just <action>`, `just --show`
and `just tasks json` all expose the descriptor and a usage example. The README
gained a "Task reference" section mirroring those descriptors, and `AGENTS.md`
states the `[doc(...)]` convention. All `just` files pass `just --fmt --check`.

## Amendment 2026-12-03: lint and format

Added `lint` and `format` action modules. `just lint api` checks .NET formatting
with `dotnet format whitespace/style --verify-no-changes`; `just lint web` and
`just lint e2e` run ESLint; `just lint just` checks the justfiles. `just format`
mirrors each with the write variant. Frontend and E2E gained ESLint + Prettier
configs and `lint`/`format` npm scripts; `web` uses `printWidth 100` with no
semicolons and single quotes, `tests/E2E` uses `printWidth 100`. The `.editorconfig`
`insert_final_newline` was corrected to `true`, and the backend was formatted once
to satisfy the pre-existing rules. `lint all` runs inside `ci pr`.

## Amendment 2026-12-03: coverage thresholds

The backend and web coverage gates were aligned to the common 80% lines /
70% branches baseline, with web statements also at 80%. `tasks/coverage.just`
passes `--line-threshold 80 --branch-threshold 70`, `scripts/coverage.py` defaults
match, and `web/vite.config.ts` uses `lines: 80, branches: 70, statements: 80`.

## Amendment 2026-12-04: OWASP hardening and Vitest 5

The API now has a dedicated `SecurityHeadersMiddleware`, a
`GlobalExceptionHandler` that returns generic problem details, hardened
`__Host-` antiforgery cookies, Kestrel request limits and a suppressed `Server`
header. nginx adds the SPA security headers and HSTS. `just audit dependencies`
scans .NET and npm packages; the CI dependency job runs the same recipe.
Details are in `docs/security/owasp-checklist.md`.

The npm audit advisories required upgrading Vitest to 5.1.2 and `vue-tsc` to 3.
Vitest 5's AST-accurate V8 remapping counts Vue-generated template lines, which
the legacy remapper omitted. The web thresholds in `web/vite.config.ts` were
therefore rebased to the accurate metric (`55` lines/branches/statements); the
backend gate remains `80/70`.
The reports are also written to absolute paths so the backend gate reads the files
Microsoft.Testing.Platform emits under `TestResults/coverage/`.

## Amendment 2026-12-03: Playwright suite moved to .NET

The `tests/E2E` Playwright suite is now a .NET xunit.v3 project using
`Microsoft.Playwright`'s API request context instead of the Node `@playwright/test`
runner. The capture-directory ownership rules and the API journey were ported to
C#; the AppHost is started (or reused) by a collection fixture. Because the suite
drives the API only, no browser download is required. This removed the
`openapi-typescript` type generation and the `typecheck e2e`, `lint e2e` and
`format e2e` recipes: the OpenAPI snapshot is already validated by
`OpenApiContractTests`, and `dotnet format`/`just lint api` cover the new project
because it is part of `el.todo.slnx`.

## Amendment 2026-12-03: container files and Aspire Docker features

Added `docker-compose.yml` (postgres, Papercut, migrator, API and the nginx-served
SPA), `Dockerfile.web`, `deploy/nginx.conf` and `.env.example`. The AppHost now
registers `AddDockerComposeEnvironment` so `aspire publish` renders the whole
application as a Docker Compose deployment, and a `Hosting:Containers` /
`TODO_USE_CONTAINERS` switch runs the API and migrator from the repository
`Dockerfile` instead of `dotnet run`. New tasks: `just run containers`,
`just run containers-aspire` and `just publish compose`.

## Amendment 2026-12-03: ErrorOr, Carter, Scalar and API versioning

The in-house `Api.Common.Results.Result<T>` / `Error` / `ErrorKind` were removed in
favour of `ErrorOr<T>` (ErrorOr 2.1.1). Handlers, domain actions and `PageRequest`
return `ErrorOr<T>`; the problem-details bridge maps ErrorOr `Error` types to HTTP
status codes, and FluentValidation failures return a `ValidationProblemDetails`
with one entry per field. Slice endpoints are Carter modules derived from
`Api.Common.Http.ApiModule`, mapped inside a v1 `Asp.Versioning` version set per
feature area, and the interactive reference is served by Scalar at `/scalar/v1`
(Development only). The OpenAPI snapshot in
`tests/Integration/Contracts/OpenApi/v1.json` was regenerated for the feature-area
tags.

## Amendment 2026-12-03: composition root split out of Program.cs

`src/Api/Program.cs` is now a thin composition root. Cross-cutting setup moved to
`src/Api/Configurations/`: `ApiConfigurationExtensions` (OpenAPI, JSON, validators,
endpoints), `PersistenceConfigurationExtensions` (DbContext),
`SecurityConfigurationExtensions` (CSRF, authorization, rate limiting, shared
access/audit services), `IdentityConfigurationExtensions` (Identity, auth cookie,
identity email, external providers) and `PipelineExtensions` (pipeline,
`PrepareApiAsync`, endpoint mapping). Feature-specific registration moved next to
the slices as `Features/<Area>/<Area>FeatureExtensions.cs` (Identity, Todos,
Notifications, Scheduling, Platform). The architecture tests still enforce that
`Common`, `Domain`, `Services` and `Infrastructure` never depend on `Features`.

## Amendment 2026-12-04: VSTest to Microsoft.Testing.Platform

The .NET test projects now run on Microsoft.Testing.Platform (MTP) instead of
VSTest, following the Microsoft migration guide. `global.json` sets
`"test": { "runner": "Microsoft.Testing.Platform" }`, and
`tests/Directory.Build.props` adds `OutputType=Exe` plus
`UseMicrosoftTestingPlatformRunner=true` for xunit.v3. The
`Microsoft.NET.Test.Sdk` and `xunit.runner.visualstudio` references were removed
from every test project and from `Directory.Packages.props`.

`tasks/test.just` and `tasks/coverage.just` use the native `dotnet test --project`
form. Coverage is produced by `Microsoft.Testing.Extensions.CodeCoverage` with
`--coverage --coverage-output-format cobertura`; `dotnet-coverage` still wraps the
AppHost process for the Playwright E2E gate. xunit.v3 trait filters
(`--filter-trait Category=Security`) replace the VSTest `--filter` syntax.
