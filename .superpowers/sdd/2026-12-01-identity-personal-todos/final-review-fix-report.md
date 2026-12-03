# Final review fix report

## Fixes

- Login sessions persist the login-time Identity security stamp. Cookie validation compares it with the current user stamp; password changes refresh the current session stamp while revoking other sessions. Updated the unshipped initial migration, designer, and model snapshot.
- Added a checked-in OpenAPI snapshot, a Development-only HTTP contract check, reproducible `openapi-typescript` generation, and a non-writing stale-types check. The contract check ignores only the environment-specific `servers` URL.
- Added focused required-field and boundary tests for the existing validators.
- Updated the README prerequisite to Node.js 20+ and documented the type regeneration/check commands.

## TDD evidence

- **Stale cookie:** `Logging__LogLevel__Default=Critical DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --filter FullyQualifiedName~ChangingSecurityStampInvalidatesExistingCookie --no-restore --verbosity quiet` failed as expected: changed stamp returned `OK`, expected `Unauthorized`. After persisting and checking the stamp, `Logging__LogLevel__Default=Critical DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --filter FullyQualifiedName~IdentityIntegrationTests --no-restore --no-build --verbosity quiet` passed (8/8).
- **Password change:** With current-session stamp refresh temporarily omitted, `Logging__LogLevel__Default=Critical DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --filter FullyQualifiedName~ChangingPasswordKeepsCurrentSessionAuthenticated --no-restore --verbosity quiet` failed as expected: `/api/v1/me` returned `Unauthorized`, expected `OK`. Restoring the refresh made the identity integration class pass (8/8).
- **OpenAPI:** Before adding the checked-in snapshot, `Logging__LogLevel__Default=Warning dotnet test tests/Integration/Integration.csproj --filter FullyQualifiedName~DevelopmentOpenApiDocumentMatchesCheckedInSnapshot --no-restore --no-build --verbosity quiet` failed because the snapshot was missing. The first captured comparison exposed only a host-specific `servers` URL. After excluding that value, `Logging__LogLevel__Default=Critical dotnet test tests/Integration/Integration.csproj --filter FullyQualifiedName~OpenApiContractTests --no-restore --no-build --verbosity quiet` passed (2/2: snapshot match and Production 404).
- **Validators:** The new tests pass against the existing rules. As a mutation check, temporarily removed CreateTodo's required-title rule; `dotnet test tests/Unit/Unit.csproj --filter FullyQualifiedName~TodoValidatorsRejectMissingTitlesAndValuesBeyondFieldLimits --no-restore --verbosity quiet` failed as expected (empty title incorrectly valid). Restoring the rule made `dotnet test tests/Unit/Unit.csproj --no-restore --verbosity quiet` pass (36/36).
- **Generated types:** Appending a stale sentinel and running `npm run check:types --prefix tests/E2E` returned nonzero with “Generated API types are stale” and did not overwrite the file. `npm run generate:types --prefix tests/E2E` followed by `npm run typecheck --prefix tests/E2E` passed.

## Verification commands and results

- `npm ci --prefix tests/E2E` — passed; lockfile install completed, no vulnerabilities.
- `npm run typecheck --prefix tests/E2E` — passed; generated types match the snapshot and `tsc --noEmit` passed.
- `DOCKER_HOST=unix:///run/user/1000/podman/podman.sock npm test --prefix tests/E2E` — passed, 3/3 E2E tests.
- `dotnet test tests/Unit/Unit.csproj --no-restore --verbosity quiet` — passed, 36/36.
- `Logging__LogLevel__Default=Critical DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --no-build --verbosity quiet` — passed, 44/44.
- `dotnet test tests/Architecture/Architecture.csproj --no-restore --verbosity quiet` — passed, 9/9.
- `Logging__LogLevel__Default=Critical DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test --solution el.todo.slnx --no-restore --no-build --verbosity quiet` — passed, 89/89 across Unit, Integration, and Architecture.
- `dotnet build el.todo.slnx --no-restore --verbosity quiet` — passed, 0 warnings and 0 errors.
- `git diff --cached --check 9a9ef7cc1c405fd7dd5083067a137dd53bc403ec` — passed for this fix wave.

## Concerns

- Initial test compilation surfaced existing nullable-reference warnings in Todo endpoints and xUnit cancellation-token analyzer warnings in integration tests. The final solution build completed with 0 warnings; these unrelated findings were not changed.
- A whole-index `git diff --cached --check` also reports trailing whitespace inherited from the base staged AppHost and Todo update test files; the base-relative check above is clean. These unrelated staged files were left untouched.
- No commits were created. Pending-Todo reopen and deferred review rulings were left unchanged.
