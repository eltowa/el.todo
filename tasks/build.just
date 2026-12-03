set working-directory := '..'

[doc('List the build tasks. Example: just build')]
default:
    @just --list build

[doc('Build the .NET solution and API. Example: just build api')]
api:
    dotnet build el.todo.slnx

[doc('Type-check and build the Vue/Vite frontend. Example: just build web')]
web:
    npm --prefix web run build

[doc('Build the API and the frontend. Example: just build all')]
all: api web
