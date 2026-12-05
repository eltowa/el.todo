set working-directory := '..'

[doc('List the coverage tasks. Example: just coverage')]
default:
    @just --list coverage

[doc('Backend unit and integration coverage with thresholds. Example: just coverage api')]
api:
    #!/usr/bin/env bash
    set -euo pipefail
    ROOT="$(pwd)"
    mkdir -p "$ROOT/coverage"
    dotnet test --project tests/Unit/Unit.csproj \
      --coverage --coverage-output-format cobertura \
      --coverage-output "$ROOT/coverage/unit.cobertura.xml"
    DOCKER_HOST="${DOCKER_HOST:-unix:///run/user/$(id -u)/podman/podman.sock}" \
      dotnet test --project tests/Integration/Integration.csproj \
      --coverage --coverage-output-format cobertura \
      --coverage-output "$ROOT/coverage/integration.cobertura.xml"
    python3 scripts/coverage.py \
      "$ROOT/coverage/unit.cobertura.xml" \
      "$ROOT/coverage/integration.cobertura.xml" \
      "$ROOT/tests/E2E/coverage/e2e.cobertura.xml" \
      --line-threshold 80 --branch-threshold 70

[doc('Frontend coverage gate. Example: just coverage web')]
web:
    npm --prefix web run test:coverage

[doc('Run the Playwright suite under dotnet-coverage. Example: just coverage e2e')]
e2e:
    #!/usr/bin/env bash
    set -euo pipefail
    export PATH="$PATH:$HOME/.dotnet/tools"
    export DOCKER_HOST="${DOCKER_HOST:-unix:///run/user/$(id -u)/podman/podman.sock}"
    ROOT="$(pwd)"
    OUT="$ROOT/tests/E2E/coverage/e2e.cobertura.xml"
    mkdir -p "$(dirname "$OUT")"
    rm -f "$OUT"

    CAPTURE_ROOT="$ROOT/tests/E2E/.e2e-capture"
    mkdir -p "$CAPTURE_ROOT"
    chmod 700 "$CAPTURE_ROOT"
    CAPTURE_DIR="$CAPTURE_ROOT/$(cat /proc/sys/kernel/random/uuid)"
    mkdir -m 700 "$CAPTURE_DIR"
    OWNER_TOKEN="$(cat /proc/sys/kernel/random/uuid)"
    printf '%s' "$OWNER_TOKEN" > "$CAPTURE_DIR/.e2e-owner"
    chmod 600 "$CAPTURE_DIR/.e2e-owner"
    : > "$CAPTURE_DIR/emails.jsonl"
    chmod 600 "$CAPTURE_DIR/emails.jsonl"
    export E2E_CAPTURE_MARKER_PATH="$CAPTURE_DIR/emails.jsonl"
    export E2E_CAPTURE_OWNER_TOKEN="$OWNER_TOKEN"
    export TODO_E2E_EMAIL_CAPTURE_PATH="$CAPTURE_DIR/emails.jsonl"

    LOG="${TMPDIR:-/tmp}/e2e-coverage-server.log"
    TODO_DISABLE_WEB=1 dotnet-coverage collect -f cobertura -o "$OUT" \
      "dotnet run --project src/AppHost/AppHost.csproj --no-launch-profile" \
      > "$LOG" 2>&1 &
    COV_PID=$!

    cleanup() {
      kill -TERM "$COV_PID" 2>/dev/null || true
      for _ in $(seq 1 30); do
        if ! kill -0 "$COV_PID" 2>/dev/null; then break; fi
        sleep 1
      done
      kill -KILL "$COV_PID" 2>/dev/null || true
      wait "$COV_PID" 2>/dev/null || true
    }
    trap cleanup EXIT

    echo "Waiting for the app host..."
    for _ in $(seq 1 120); do
      if curl -sfk https://localhost:7141/api/v1/auth/antiforgery > /dev/null 2>&1; then
        echo "App host is up."
        break
      fi
      sleep 2
    done

    dotnet test --project tests/E2E/E2E.csproj

    echo "Stopping the covered app host to flush the report..."
    cleanup
    trap - EXIT

    if [[ -f "$OUT" ]]; then
      echo "E2E coverage report: $OUT"
    else
      echo "ERROR: no coverage report was written" >&2
      exit 1
    fi

[doc('Run every coverage gate, including Playwright. Example: just coverage all')]
all: api web e2e
