set working-directory := '..'

[doc('List the run tasks. Example: just run')]
default:
    @just --list run

[doc('Run the Aspire AppHost (database, migrator, API, web, Papercut). Example: just run api')]
api:
    DOCKER_HOST="${DOCKER_HOST:-unix:///run/user/$(id -u)/podman/podman.sock}" dotnet run --project src/AppHost/AppHost.csproj

[doc('Run the API and migrator as containers through Aspire. Example: just run containers-aspire')]
containers-aspire:
    TODO_USE_CONTAINERS=true DOCKER_HOST="${DOCKER_HOST:-unix:///run/user/$(id -u)/podman/podman.sock}" dotnet run --project src/AppHost/AppHost.csproj

[doc('Run the Docker Compose stack (postgres, papercut, migrator, api, web). Example: just run containers')]
containers:
    docker compose up --build

[doc('Start the Vite dev server on its own. Example: just run web')]
web:
    npm --prefix web run dev
