# Just Task CLI Implementation Plan

> **Note:** the module layout below was later inverted to action-first grouping
> (`just build api` instead of `just api build`). See the "Amendment 2026-12-03"
> section of `docs/superpowers/specs/2026-12-03-just-task-cli-design.md`.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace README-and-scripts command sprawl with one discoverable `just` CLI: per-workspace modules, wrapper scripts only for genuine logic, and first-class coverage/CI stages.

**Architecture:** A root `justfile` lists tasks and loads five modules from `tasks/`. Every module sets `working-directory := '..'` so paths stay repo-relative. Cross-module orchestration shells out with `just <module> <recipe>` (just modules do not support `module::recipe` dependencies). `scripts/coverage.py` stays as the only helper; `coverage.sh` and `coverage-e2e.sh` are deleted and their orchestration moves into `tasks/ci.just` and `tasks/e2e.just`.

**Tech Stack:** just 1.59, .NET SDK 11.0.100, Node 20+/npm, Python 3, Playwright, Podman/Testcontainers.

**Spec:** `docs/superpowers/specs/2026-12-03-just-task-cli-design.md`

## Global Constraints

- `just` 1.59+; `.NET SDK` 11.0.100; Node 20+; Python 3; `dotnet-coverage` and `dotnet-ef` on `PATH` or in `~/.dotnet/tools`.
- When `DOCKER_HOST` is unset, container-dependent recipes default to `unix:///run/user/$(id -u)/podman/podman.sock`. Never override an explicit value.
- No `module::recipe` dependencies; call `just <module> <recipe>`.
- Every recipe starts with exactly one `#` doc line.
- Only `scripts/coverage.py` may remain under `scripts/`. No `.sh` wrappers.
- API coverage thresholds: 70% lines, 80% branches. Web thresholds stay in `web/vite.config.ts`.
- Delete `scripts/coverage.sh`, `scripts/coverage-e2e.sh`, and `scripts/__pycache__/`.

## Review Focus

1. A clean clone has no `tests/E2E/coverage/e2e.cobertura.xml`; `just ci coverage` must skip it with a notice, not crash.
2. Running `just` from a subdirectory must still resolve the root justfile and root-relative paths.
3. `DOCKER_HOST=` (explicit empty) must behave like unset and use the Podman default.
4. `just tasks json` must print only valid JSON on stdout, including `doc`, `source`, and `body`.
5. `just ci pr` must not touch Podman/Testcontainers; integration runs only in `main`/`full`.
6. Deleting the old scripts must leave no live references outside `docs/`.
7. `clean` must delete only generated `bin`, `obj`, coverage, and test-result directories.

---

### Task 1: Root CLI plus API and DB modules

**Files:**
- Create: `justfile`
- Create: `tasks/api.just`
- Create: `tasks/db.just`

**Interfaces:**
- Consumes: nothing.
- Produces: `just` (grouped list), `just tasks [text|json]`, `just setup`, `just doctor`, `just run`, `just build`, `just test`, `just clean`; `just api build|test|test-unit|test-architecture|test-integration|format`; `just db migrate|add|list|pending`.

- [ ] **Step 1: Create `tasks/api.just`**

```just
set working-directory := '..'

# Build the solution (restores packages)
build:
    dotnet build el.todo.slnx

# Run unit, architecture and integration tests
test: test-unit test-architecture test-integration

# Run unit tests
test-unit:
    dotnet test tests/Unit/Unit.csproj

# Run architecture tests
test-architecture:
    dotnet test tests/Architecture/Architecture.csproj

# Run integration tests (Testcontainers; needs DOCKER_HOST)
test-integration:
    DOCKER_HOST="${DOCKER_HOST:-unix:///run/user/$(id -u)/podman/podman.sock}" dotnet test tests/Integration/Integration.csproj

# Format the solution
format:
    dotnet format el.todo.slnx
```

- [ ] **Step 2: Create `tasks/db.just`**

```just
set working-directory := '..'

# Apply migrations to a local PostgreSQL database
migrate:
    env 'ConnectionStrings__todo-db=Host=localhost;Database=todo;Username=postgres;Password=postgres' \
      dotnet ef database update \
      --project src/Api/Api.csproj \
      --startup-project src/Api/Api.csproj \
      --context AppDbContext

# Create a migration (usage: just db add <Name>)
add name:
    dotnet ef migrations add {{name}} \
      --project src/Api/Api.csproj \
      --startup-project src/Api/Api.csproj \
      --context AppDbContext \
      --output-dir Infrastructure/Persistence/Migrations

# List applied and pending migrations
list:
    dotnet ef migrations list \
      --project src/Api/Api.csproj \
      --startup-project src/Api/Api.csproj \
      --context AppDbContext

# Fail when the model snapshot has uncommitted changes
pending:
    dotnet ef migrations has-pending-model-changes \
      --project src/Api/Api.csproj \
      --startup-project src/Api/Api.csproj \
      --context AppDbContext
```

- [ ] **Step 3: Create the root `justfile`**

```just
mod api 'tasks/api.just'
mod db 'tasks/db.just'

# List every task, including module recipes
default:
    @just --list --list-submodules

# Print the task catalog; `just tasks json` is the agent view
tasks format="text":
    #!/usr/bin/env bash
    set -euo pipefail
    if [[ "{{format}}" == "json" ]]; then
        just --dump --dump-format json
    else
        just --list --list-submodules
    fi

# Install backend and frontend dependencies
setup:
    dotnet restore el.todo.slnx
    npm ci --prefix web
    npm ci --prefix tests/E2E

# Report tool versions and container socket status
doctor:
    #!/usr/bin/env bash
    set -uo pipefail
    printf 'dotnet:          %s\n' "$(dotnet --version 2>/dev/null || echo missing)"
    printf 'node:            %s\n' "$(node --version 2>/dev/null || echo missing)"
    printf 'npm:             %s\n' "$(npm --version 2>/dev/null || echo missing)"
    printf 'python:          %s\n' "$(python3 --version 2>/dev/null || echo missing)"
    printf 'just:            %s\n' "$(just --version 2>/dev/null | cut -d' ' -f2 || echo missing)"
    printf 'dotnet-coverage: %s\n' "$(command -v dotnet-coverage >/dev/null && echo present || echo missing)"
    printf 'dotnet-ef:       %s\n' "$(command -v dotnet-ef >/dev/null && echo present || echo missing)"
    if [[ -n "${DOCKER_HOST:-}" ]]; then
        printf 'DOCKER_HOST:     %s\n' "$DOCKER_HOST"
    elif [[ -S "/run/user/$(id -u)/podman/podman.sock" ]]; then
        printf 'podman socket:   available; export DOCKER_HOST=unix:///run/user/%s/podman/podman.sock\n' "$(id -u)"
    else
        printf 'podman socket:   not found\n'
    fi

# Run the Aspire AppHost (database, migrator, API, web, Papercut)
run:
    DOCKER_HOST="${DOCKER_HOST:-unix:///run/user/$(id -u)/podman/podman.sock}" dotnet run --project src/AppHost/AppHost.csproj

# Build the API
build:
    @just api build

# Run the .NET test suites
test:
    @just api test

# Remove build and coverage artifacts
clean:
    #!/usr/bin/env bash
    set -euo pipefail
    find src tests -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} +
    rm -rf coverage tests/E2E/coverage tests/E2E/test-results web/coverage
    echo "Removed build and coverage artifacts."
```

- [ ] **Step 4: Verify the task catalog and JSON contract**

Run:

```bash
just --list --list-submodules
just tasks json | python3 -m json.tool > /dev/null
just --show api build
cd tasks && just --list
```

Expected: the list shows root recipes plus `api` and `db` modules; the JSON parses; `--show` prints the `build` recipe; running from `tasks/` still resolves the root justfile.

- [ ] **Step 5: Verify the dry-run commands**

Run:

```bash
just -n api test-integration
DOCKER_HOST= bash -c 'echo "${DOCKER_HOST:-unix:///run/user/$(id -u)/podman/podman.sock}"'
```

Expected: the dry run prints the integration command; the second line prints the Podman socket URL even with an empty `DOCKER_HOST`.

- [ ] **Step 6: Commit**

```bash
git add justfile tasks/api.just tasks/db.just
git commit -m "feat(cli): add just root, api and db task modules"
```

---

### Task 2: Web module

**Files:**
- Create: `tasks/web.just`
- Modify: `justfile` (add `mod web`; extend `build` and `test`)

**Interfaces:**
- Consumes: root recipes from Task 1.
- Produces: `just web install|dev|build|typecheck|test|coverage`; root `just build` and `just test` now include the web workspace.

- [ ] **Step 1: Create `tasks/web.just`**

```just
set working-directory := '..'

# Install frontend dependencies
install:
    npm ci --prefix web

# Start the Vite dev server
dev:
    npm --prefix web run dev

# Type-check and build the frontend
build:
    npm --prefix web run build

# Type-check the frontend
typecheck:
    npm --prefix web run typecheck

# Run frontend unit tests
test:
    npm --prefix web run test

# Run frontend tests with the coverage gate
coverage:
    npm --prefix web run test:coverage
```

- [ ] **Step 2: Wire the module into the root justfile**

Add `mod web 'tasks/web.just'` beside the other `mod` lines. Change the root recipes to:

```just
# Build the API and frontend
build:
    @just api build
    @just web build

# Run the .NET suites and frontend unit tests
test:
    @just api test
    @just web test
```

- [ ] **Step 3: Verify the module and dry-run recipes**

Run:

```bash
just --list web
just -n web build
just -n web test
```

Expected: the module lists all six recipes; dry runs print the npm commands from the repo root.

- [ ] **Step 4: Commit**

```bash
git add justfile tasks/web.just
git commit -m "feat(cli): add web task module"
```

---

### Task 3: E2E module and retirement of `coverage-e2e.sh`

**Files:**
- Create: `tasks/e2e.just`
- Modify: `justfile` (add `mod e2e`)
- Delete: `scripts/coverage-e2e.sh`

**Interfaces:**
- Consumes: root `justfile` module loading.
- Produces: `just e2e install|typecheck|types|test|coverage`. `just e2e coverage` writes `tests/E2E/coverage/e2e.cobertura.xml`.

- [ ] **Step 1: Create `tasks/e2e.just`**

```just
set working-directory := '..'

# Install Playwright and type dependencies
install:
    npm ci --prefix tests/E2E

# Type-check generated API types without rewriting them
typecheck:
    npm --prefix tests/E2E run typecheck

# Regenerate API types from the OpenAPI snapshot
types:
    npm --prefix tests/E2E run generate:types

# Run the Playwright API suite
test:
    DOCKER_HOST="${DOCKER_HOST:-unix:///run/user/$(id -u)/podman/podman.sock}" npm --prefix tests/E2E test

# Run the Playwright suite under dotnet-coverage
coverage:
    #!/usr/bin/env bash
    set -euo pipefail
    export PATH="$PATH:$HOME/.dotnet/tools"
    export DOCKER_HOST="${DOCKER_HOST:-unix:///run/user/$(id -u)/podman/podman.sock}"
    ROOT="$(pwd)"
    OUT="$ROOT/tests/E2E/coverage/e2e.cobertura.xml"
    mkdir -p "$(dirname "$OUT")"
    rm -f "$OUT"

    CAPTURE_ROOT="$ROOT/tests/E2E/.e2e-capture"
    mkdir -p "$CAPTURE_ROOT"
    chmod 700 "$CAPTURE_ROOT"
    CAPTURE_DIR="$CAPTURE_ROOT/$(cat /proc/sys/kernel/random/uuid)"
    mkdir -m 700 "$CAPTURE_DIR"
    OWNER_TOKEN="$(cat /proc/sys/kernel/random/uuid)"
    printf '%s' "$OWNER_TOKEN" > "$CAPTURE_DIR/.playwright-owner"
    chmod 600 "$CAPTURE_DIR/.playwright-owner"
    : > "$CAPTURE_DIR/emails.jsonl"
    chmod 600 "$CAPTURE_DIR/emails.jsonl"
    export PLAYWRIGHT_TODO_E2E_EMAIL_CAPTURE_PATH="$CAPTURE_DIR/emails.jsonl"
    export PLAYWRIGHT_TODO_E2E_CAPTURE_OWNER_TOKEN="$OWNER_TOKEN"
    export TODO_E2E_EMAIL_CAPTURE_PATH="$CAPTURE_DIR/emails.jsonl"

    LOG="${TMPDIR:-/tmp}/e2e-coverage-server.log"
    TODO_DISABLE_WEB=1 dotnet-coverage collect -f cobertura -o "$OUT" \
      "dotnet run --project src/AppHost/AppHost.csproj --no-launch-profile" \
      > "$LOG" 2>&1 &
    COV_PID=$!

    cleanup() {
      kill -TERM "$COV_PID" 2>/dev/null || true
      for _ in $(seq 1 30); do
        if ! kill -0 "$COV_PID" 2>/dev/null; then break; fi
        sleep 1
      done
      kill -KILL "$COV_PID" 2>/dev/null || true
      wait "$COV_PID" 2>/dev/null || true
    }
    trap cleanup EXIT

    echo "Waiting for the app host..."
    for _ in $(seq 1 120); do
      if curl -sfk https://localhost:7141/api/v1/auth/antiforgery > /dev/null 2>&1; then
        echo "App host is up."
        break
      fi
      sleep 2
    done

    npm --prefix tests/E2E run test

    echo "Stopping the covered app host to flush the report..."
    cleanup
    trap - EXIT

    if [[ -f "$OUT" ]]; then
      echo "E2E coverage report: $OUT"
    else
      echo "ERROR: no coverage report was written" >&2
      exit 1
    fi
```

- [ ] **Step 2: Wire the module and remove the old wrapper**

Add `mod e2e 'tasks/e2e.just'` to the root justfile. Delete the old script:

```bash
git rm scripts/coverage-e2e.sh
```

- [ ] **Step 3: Verify the module and recipe syntax**

Run:

```bash
just --list e2e
just -n e2e test
just --dump --dump-format json | python3 -c 'import json,sys; d=json.load(sys.stdin); body=d["modules"]["e2e"]["recipes"]["coverage"]["body"]; print("\n".join(line for recipe in body for line in recipe))' > /tmp/opencode/e2e-coverage.sh
bash -n /tmp/opencode/e2e-coverage.sh
```

Expected: the module lists five recipes; the dry run prints the Playwright command; `bash -n` reports no syntax errors.

- [ ] **Step 4: Commit**

```bash
git add justfile tasks/e2e.just
git commit -m "feat(cli): add e2e task module and retire coverage-e2e.sh"
```

---

### Task 4: Coverage and CI modules, retirement of `coverage.sh`

**Files:**
- Create: `tasks/ci.just`
- Modify: `justfile` (add `mod ci` and root `coverage`)
- Modify: `scripts/coverage.py` (skip missing reports)
- Delete: `scripts/coverage.sh`

**Interfaces:**
- Consumes: `just api ...`, `just web ...`, `just e2e ...`.
- Produces: `just ci pr|main|full|coverage|e2e`; root `just coverage`; `scripts/coverage.py` now skips missing report paths and errors only when no reports exist.

- [ ] **Step 1: Write the failing check for missing reports**

Run:

```bash
python3 scripts/coverage.py /does/not/exist.cobertura.xml --line-threshold 0 --branch-threshold 0
```

Expected: FAIL with a `FileNotFoundError` traceback. This is the behavior the next step removes.

- [ ] **Step 2: Make `coverage.py` skip missing reports**

Add `from pathlib import Path` to the imports. In `main()`, replace the collection loop with:

```python
    reports = []
    for path in args.reports:
        if Path(path).exists():
            reports.append(path)
        else:
            print(f"Skipping missing coverage report: {path}", file=sys.stderr)

    if not reports:
        print("ERROR: no coverage reports found", file=sys.stderr)
        return 1

    merged: dict[str, dict] = {}
    for path in reports:
        merged = merge(merged, collect(path, args.area))
```

- [ ] **Step 3: Re-run the check and a real-report check**

Run:

```bash
python3 scripts/coverage.py /does/not/exist.cobertura.xml --line-threshold 0 --branch-threshold 0; echo "exit=$?"
python3 scripts/coverage.py tests/E2E/coverage/e2e.cobertura.xml /does/not/exist.cobertura.xml --line-threshold 0 --branch-threshold 0; echo "exit=$?"
```

Expected: the first exits 1 with `ERROR: no coverage reports found` and no traceback; the second skips the missing path and exits 0.

- [ ] **Step 4: Create `tasks/ci.just`**

```just
set working-directory := '..'

# Fast gate: build, unit/architecture tests, web and e2e typechecks
pr:
    @just api build
    @just api test-unit
    @just api test-architecture
    @just web typecheck
    @just e2e typecheck

# Main gate: pr plus coverage (unit, integration, web)
main:
    @just ci pr
    @just ci coverage

# Full gate: main plus Playwright under dotnet-coverage
full:
    @just ci pr
    @just e2e coverage
    @just ci coverage

# Run unit and integration tests with coverage and enforce thresholds
coverage:
    #!/usr/bin/env bash
    set -euo pipefail
    mkdir -p coverage
    dotnet test tests/Unit/Unit.csproj \
      --coverage --coverage-output-format cobertura \
      --coverage-output coverage/unit.cobertura.xml
    DOCKER_HOST="${DOCKER_HOST:-unix:///run/user/$(id -u)/podman/podman.sock}" \
      dotnet test tests/Integration/Integration.csproj \
      --coverage --coverage-output-format cobertura \
      --coverage-output coverage/integration.cobertura.xml
    python3 scripts/coverage.py \
      coverage/unit.cobertura.xml \
      coverage/integration.cobertura.xml \
      tests/E2E/coverage/e2e.cobertura.xml \
      --line-threshold 70 --branch-threshold 80
    npm --prefix web run test:coverage

# Run the Playwright API suite
e2e:
    @just e2e test
```

- [ ] **Step 5: Wire the module and root coverage recipe**

Add `mod ci 'tasks/ci.just'` to the root justfile and add:

```just
# Run backend and frontend coverage gates
coverage:
    @just ci coverage
```

Then delete the old wrapper:

```bash
git rm scripts/coverage.sh
```

- [ ] **Step 6: Verify the CI surface without Podman**

Run:

```bash
just --list ci
just -n ci pr
DOCKER_HOST=unix:///does-not-exist.sock just ci pr
```

Expected: the module lists `pr`, `main`, `full`, `coverage`, `e2e`; the dry run prints only build/unit/architecture/typecheck calls; the real `ci pr` run passes without touching the fake Docker socket.

- [ ] **Step 7: Commit**

```bash
git add justfile tasks/ci.just scripts/coverage.py
git commit -m "feat(cli): add coverage and ci modules, retire coverage.sh"
```

---

### Task 5: Documentation and final gate

**Files:**
- Create: `AGENTS.md`
- Modify: `README.md`
- Delete: `scripts/__pycache__/`

**Interfaces:**
- Consumes: every recipe from Tasks 1–4.
- Produces: human and agent entry points that point at the CLI rather than pasted commands.

- [ ] **Step 1: Write `AGENTS.md`**

```markdown
# Agent Guide

## Task CLI

- Discover tasks with `just` or `just --list --list-submodules`.
- Read the machine catalog with `just tasks json` (doc, source and body per recipe).
- Inspect one task with `just --show <module> <recipe>`.
- Run commands from the repository root.

## Gates

- `just ci pr` — build, unit/architecture tests, web and E2E typechecks.
- `just ci main` — `pr` plus unit/integration/web coverage.
- `just ci full` — `main` plus Playwright under `dotnet-coverage`.
- `just coverage` — backend and frontend coverage gates.

## Rules

- Do not add shell wrappers for simple tasks; put the command in a just recipe.
- Keep complex orchestration inside a shebang recipe. `scripts/coverage.py` is the
  only helper script because it owns cobertura merging and thresholds.
- Never bypass the CLI with ad-hoc commands when a task exists.
```

- [ ] **Step 2: Rewrite the README command sections**

Keep the intro and prerequisites. Replace the run, migration, E2E, and verification command blocks with:

```bash
just                 # grouped task list
just doctor          # tool versions and Podman socket
just setup           # restore .NET and install npm dependencies
just run             # Aspire AppHost
just ci pr           # fast local gate
just ci main         # add integration + coverage
just ci full         # add Playwright + E2E coverage
```

Keep the `DOCKER_HOST` prerequisite and the migration note, pointing at `just db migrate` / `just db add <Name>`. Point Playwright users at `just e2e install`, `just e2e typecheck`, `just e2e test`, and `just e2e types`.

- [ ] **Step 3: Remove the Python cache and stale references**

```bash
rm -rf scripts/__pycache__
grep -rn "coverage\.sh\|coverage-e2e\.sh" --exclude-dir=.git --exclude-dir=docs --exclude-dir=bin --exclude-dir=obj . || true
```

Expected: no matches outside `docs/`.

- [ ] **Step 4: Verify `clean` only removes generated paths**

Run:

```bash
touch src/Api/.clean-probe
mkdir -p coverage && touch coverage/.clean-probe
just clean
test -e src/Api/.clean-probe
test ! -e coverage/.clean-probe
rm src/Api/.clean-probe
```

Expected: the source probe survives, the coverage probe is removed, and `clean` exits 0.

- [ ] **Step 5: Run the final gate**

Run:

```bash
just --list --list-submodules
just tasks json | python3 -m json.tool > /dev/null
just doctor
DOCKER_HOST=unix:///does-not-exist.sock just ci pr
```

Expected: all recipes listed, JSON parses, doctor prints versions and exits 0, and `ci pr` passes without Podman.

- [ ] **Step 6: Commit**

```bash
git add AGENTS.md README.md
git commit -m "docs(cli): document the just task surface for humans and agents"
```

---

## Self-Review Notes

- Spec coverage: root CLI, api/web/e2e/db/ci modules, coverage stages, wrapper removal, AGENTS.md, README — all mapped to Tasks 1–5.
- Recipe names are consistent across modules and CI orchestration: `test-unit`, `test-architecture`, `test-integration`, `types`, `coverage`, `pending`.
- Cross-module calls use `just <module> <recipe>` because `api::build` dependencies are not supported.
- The missing-report behavior, the no-Podman `ci pr` gate, and `clean` scope are all explicitly verified.
