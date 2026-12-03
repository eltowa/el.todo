### Task 7: Add architecture and security tests

**Files:**
- Create: `tests/Architecture/VerticalSliceArchitectureTests.cs`
- Create: `tests/Integration/Security/AuthorizationSweepTests.cs`
- Create: `tests/Integration/Security/CsrfTests.cs`
- Create: `tests/Integration/Security/LogLeakTests.cs`
- Create: `src/Api/Common/Http/CorrelationIdMiddleware.cs`
- Modify: `tests/Architecture/Architecture.csproj`
- Modify: `src/Api/Program.cs`

**Interfaces:**
- Produces: architecture test suite enforcing AT-01 through AT-09.
- Produces: correlation and security headers for all endpoints.

- [ ] **Step 1: Write architecture tests.**

Enforce AT-01 through AT-09: slice isolation (same-area `_Shared` allowed); `Common`, `Domain`, `Services` and `Infrastructure` do not reference `Features`; `Domain` does not reference EF Core, ASP.NET Core or Infrastructure; each endpoint declares authorization or anonymous access; no `DateTime.Now`, `DateTime.UtcNow` or `DateTimeOffset.UtcNow`; request records contain no actor/owner/user identity fields; `IgnoreQueryFilters()` appears only in allow-listed lifecycle slices; entities have no public setters; and the DI container validates without constructor cycles.

- [ ] **Step 2: Write security tests.**

Cover missing-antiforgery rejection for authenticated state-changing routes, role-less cross-user todo 404 across the personal todo lifecycle, no password/token/email text in logs, and session revocation. Explicitly anonymous Identity endpoints are exempt from antiforgery per the approved design.

Mark each security integration test class with xUnit v3 trait `[Trait("Category", "Security")]` so the focused MTP run can select it.

- [ ] **Step 3: Implement missing security middleware/configuration.**

Add `X-Correlation-Id` equal to the trace ID and problem-details correlation ID, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, and HSTS outside Development. Preserve the existing cookie policy and validate antiforgery before authenticated mutations.

- [ ] **Step 4: Verify architecture/security tests.**

Run architecture tests with `dotnet test --project tests/Architecture/Architecture.csproj`. Run security integration tests with `DOCKER_HOST=unix:///run/user/<uid>/podman/podman.sock dotnet test --project tests/Integration/Integration.csproj --filter-trait Category=Security` (SDK 11 / xUnit v3 / Microsoft.Testing.Platform).
Expected: all architecture and security tests pass.

