set working-directory := '..'

[doc('List the publish tasks. Example: just publish')]
default:
    @just --list publish

[doc('Publish the API and Migrator into build/api. Example: just publish api')]
api:
    dotnet publish src/Api/Api.csproj --configuration Release --output build/api -p:Version="${VERSION:-0.1.0}"
    dotnet publish src/Migrator/Migrator.csproj --configuration Release --output build/migrator -p:Version="${VERSION:-0.1.0}"

[doc('Build the frontend into build/web. Example: just publish web')]
web:
    #!/usr/bin/env bash
    set -euo pipefail
    rm -rf build/web
    npm --prefix web run build
    mkdir -p build/web
    cp -R web/dist/. build/web/

[doc('Publish the API, Migrator and frontend into build/. Example: just publish all')]
all: api web

[doc('Archive the published artifacts into build/dist. Example: just publish package')]
package: all
    #!/usr/bin/env bash
    set -euo pipefail
    rm -rf build/dist
    mkdir -p build/dist
    tar -C build -czf build/dist/el-todo-api.tar.gz api migrator
    tar -C build -czf build/dist/el-todo-web.tar.gz web
    ls -lh build/dist

[doc('Generate the Aspire Docker Compose deployment into build/compose. Example: just publish compose')]
compose:
    aspire publish --apphost src/AppHost/AppHost.csproj -o build/compose --non-interactive --nologo

[doc('Remove build output. Example: just publish clean')]
clean:
    rm -rf build
