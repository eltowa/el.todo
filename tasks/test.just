set working-directory := '..'

[doc('List the test tasks. Example: just test')]
default:
    @just --list test

[doc('Run the API unit, architecture and integration suites. Example: just test api')]
api: unit architecture integration

[doc('Run the backend unit tests. Example: just test unit')]
unit:
    dotnet test --project tests/Unit/Unit.csproj

[doc('Run the architecture tests. Example: just test architecture')]
architecture:
    dotnet test --project tests/Architecture/Architecture.csproj

[doc('Run the integration tests via Testcontainers; needs DOCKER_HOST. Example: just test integration')]
integration:
    DOCKER_HOST="${DOCKER_HOST:-unix:///run/user/$(id -u)/podman/podman.sock}" dotnet test --project tests/Integration/Integration.csproj

[doc('Run the frontend unit tests. Example: just test web')]
web:
    npm --prefix web run test

[doc('Run the Playwright API suite against the AppHost. Example: just test e2e')]
e2e:
    DOCKER_HOST="${DOCKER_HOST:-unix:///run/user/$(id -u)/podman/podman.sock}" dotnet test --project tests/E2E/E2E.csproj

[doc('Run every suite: .NET, frontend and Playwright. Example: just test all')]
all: unit architecture integration web e2e
