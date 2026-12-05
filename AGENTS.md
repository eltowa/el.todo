# Agent Guide

## Task CLI

- Tasks are named `just <action> <target>`, for example `just build api` or `just test unit`.
- Every task carries a detailed descriptor and a usage example in its `[doc(...)]`.
- Discover tasks with `just`, or one action with `just <action>`.
- Read the machine catalog with `just tasks json` (doc, source and body per recipe).
- Inspect one task with `just --show <action> <target>`.
- .NET tests run on Microsoft.Testing.Platform (xunit.v3); use
  `dotnet test --project <csproj>` and xunit.v3 filters such as
  `--filter-trait Category=Security`.
- Human-readable reference with examples: the "Task reference" section of `README.md`.
- Run commands from the repository root.

## Gates

- `just ci pr` — build, unit/architecture tests, typechecks and lint.
- `just ci main` — `pr` plus backend and web coverage.
- `just ci full` — `pr` plus backend, web and Playwright coverage.
- `just coverage all` — every coverage gate.
- `just lint all` — ESLint (web), `dotnet format` check (api and E2E) and justfile format.
- `just audit dependencies` — .NET and npm known-vulnerability scan (non-blocking
  in CI until the vulnerability budget is triaged).
- `just publish package` — deployable API, migrator and frontend archives in `build/`.

## Containers

- `just run containers` — Docker Compose stack (postgres, Papercut, migrator, API, web).
- `just run containers-aspire` — API and migrator run from `Dockerfile` through Aspire.
- `just publish compose` — `aspire publish` Compose output in `build/compose`.

## CI/CD

- `.github/workflows/ci.yml` runs `just ci pr` on pull requests and `just ci main`
  on `main`/`dev`, plus a non-blocking dependency vulnerability scan.
- `.github/workflows/publish.yml` runs `just publish package` on `main`, uploads
  `build/dist/*.tar.gz` and pushes `ghcr.io/<owner>/<repo>`.
- `.github/workflows/release.yml` runs on `v*` tags, attaches the archives to a
  GitHub Release and pushes semver-tagged images.
- Keep commands behind `just` recipes; add a recipe before putting a raw command
  in a workflow.

## Rules

- Do not add shell wrappers for simple tasks; put the command in a just recipe.
- Keep complex orchestration inside a shebang recipe. `scripts/coverage.py` is the
  only helper script because it owns cobertura merging and thresholds.
- Group recipes by action (`build`, `test`, `coverage`, ...) with the workspace or
  scope as the recipe name.
- Give every recipe a `[doc('Descriptor. Example: just <action> <target>')]` and keep
  the README task reference in sync.
- Lint configs live beside each workspace: `web/eslint.config.js`, `web/.prettierrc.json`,
  and `.editorconfig` for the .NET solution (including the .NET `tests/E2E` Playwright suite).
- Keep `src/Api/Program.cs` a thin composition root: cross-cutting setup goes in
  `src/Api/Configurations/`, and feature registration goes in
  `Features/<Area>/<Area>FeatureExtensions.cs` next to the slices.
- Slice endpoints are Carter modules derived from `Api.Common.Http.ApiModule`; return
  `ErrorOr<T>` from handlers and let `ValidationFilter` emit multi-field problem details.
- Cross-cutting security headers, cookie hardening, request limits and exception
  shielding live in `src/Api/Common/Http` and `src/Api/Configurations`; do not add
  response headers ad hoc inside slices.
- Never bypass the CLI with ad-hoc commands when a task exists.
