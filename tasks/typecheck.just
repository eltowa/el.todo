set working-directory := '..'

[doc('List the typecheck tasks. Example: just typecheck')]
default:
    @just --list typecheck

[doc('Type-check the Vue/Vite frontend. Example: just typecheck web')]
web:
    npm --prefix web run typecheck

[doc('Type-check the frontend. Example: just typecheck all')]
all: web
