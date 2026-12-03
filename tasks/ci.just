set working-directory := '..'

[doc('List the CI stages. Example: just ci')]
default:
    @just --list ci

[doc('Fast gate: build, unit/architecture tests, typechecks and lint. Example: just ci pr')]
pr:
    @just build api
    @just test unit
    @just test architecture
    @just typecheck web
    @just lint all

[doc('Main gate: pr plus backend and web coverage. Example: just ci main')]
main:
    @just ci pr
    @just coverage api
    @just coverage web

[doc('Full gate: pr plus backend, web and Playwright coverage. Example: just ci full')]
full:
    @just ci pr
    @just coverage all
