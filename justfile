mod build 'tasks/build.just'
mod publish 'tasks/publish.just'
mod test 'tasks/test.just'
mod run 'tasks/run.just'
mod typecheck 'tasks/typecheck.just'
mod lint 'tasks/lint.just'
mod audit 'tasks/audit.just'
mod format 'tasks/format.just'
mod coverage 'tasks/coverage.just'
mod migrate 'tasks/migrate.just'
mod ci 'tasks/ci.just'

[doc('Show the task catalog with descriptors and examples. Example: just')]
default:
    @just --list --list-submodules

[doc('Print the task catalog; pass json for the agent view. Example: just tasks json')]
tasks format="text":
    #!/usr/bin/env bash
    set -euo pipefail
    if [[ "{{ format }}" == "json" ]]; then
        just --dump --dump-format json
    else
        just --list --list-submodules
    fi

[doc('Restore .NET packages and install npm dependencies. Example: just setup')]
setup:
    dotnet restore el.todo.slnx
    npm ci --prefix web

[doc('Report tool versions and the Podman socket status. Example: just doctor')]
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

[doc('Remove build and coverage artifacts. Example: just clean')]
clean:
    #!/usr/bin/env bash
    set -euo pipefail
    find src tests -type d \( -name node_modules -o -name .git \) -prune -o \
      -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} +
    rm -rf coverage TestResults web/coverage web/dist build \
      tests/E2E/coverage tests/E2E/test-results tests/E2E/.e2e-capture
    echo "Removed build and coverage artifacts."
