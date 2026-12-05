set working-directory := '..'

[doc('List the dependency audit tasks. Example: just audit')]
default:
    @just --list audit

[doc('Scan .NET and npm dependencies for known vulnerabilities. Example: just audit dependencies')]
dependencies:
    #!/usr/bin/env bash
    set -euo pipefail
    dotnet list el.todo.slnx package --vulnerable --include-transitive
    npm audit --prefix web --audit-level=high
