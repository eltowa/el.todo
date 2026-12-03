set working-directory := '..'

[doc('List the lint tasks. Example: just lint')]
default:
    @just --list lint

[doc('Check .NET formatting without changing files. Example: just lint api')]
api:
    dotnet format el.todo.slnx whitespace --verify-no-changes --no-restore
    dotnet format el.todo.slnx style --verify-no-changes --no-restore

[doc('Lint the frontend with ESLint. Example: just lint web')]
web:
    npm --prefix web run lint

[doc('Check the justfiles are formatted. Example: just lint just')]
just:
    #!/usr/bin/env bash
    set -euo pipefail
    just --fmt --check -f justfile
    for f in tasks/*.just; do
      just --fmt --check -f "$f"
    done

[doc('Lint every workspace. Example: just lint all')]
all: api web just
