set working-directory := '..'

[doc('List the format tasks. Example: just format')]
default:
    @just --list format

[doc('Format .NET code with dotnet format. Example: just format api')]
api:
    dotnet format el.todo.slnx whitespace --no-restore
    dotnet format el.todo.slnx style --no-restore

[doc('Format the frontend with Prettier. Example: just format web')]
web:
    npm --prefix web run format

[doc('Format the justfiles. Example: just format just')]
just:
    #!/usr/bin/env bash
    set -euo pipefail
    just --fmt -f justfile
    for f in tasks/*.just; do
      just --fmt -f "$f"
    done

[doc('Format every workspace. Example: just format all')]
all: api web just
