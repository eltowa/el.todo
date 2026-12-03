### Task 2: Add common contracts, current-user, endpoints and error handling

**Files:**
- Create: `src/Api/Common/Results/Result.cs`
- Create: `src/Api/Common/Results/Error.cs`
- Create: `src/Api/Common/Http/IEndpoint.cs`
- Create: `src/Api/Common/Http/EndpointExtensions.cs`
- Create: `src/Api/Common/Http/ProblemDetailsExtensions.cs`
- Create: `src/Api/Common/Validation/ValidationFilter.cs`
- Create: `src/Api/Services/ICurrentUser.cs`
- Create: `src/Api/Infrastructure/Security/CurrentUser.cs`
- Test: `tests/Unit/Common/ResultTests.cs`

**Interfaces:**
- Produces: `Result<T>.Ok(T)`, `Result<T>.Fail(Error)`, `ErrorKind`, and `IEndpoint.Map(IEndpointRouteBuilder)`.
- Produces: `ICurrentUser.UserId`, `IsAuthenticated`.

- [ ] **Step 1: Write failing unit tests for result success/failure and HTTP status mapping.**

Add tests asserting validation→400, unauthenticated→401, forbidden→403, not found→404, conflict→409, gone→410, payload too large→413 and unexpected→500.

- [ ] **Step 2: Implement `Result<T>`, error kinds and a problem-details mapper.**

Use stable machine-readable `Error.Code`, safe `Detail`, optional field errors and central correlation ID lookup.

- [ ] **Step 3: Implement `IEndpoint` discovery and endpoint registration.**

Assembly scan for `IEndpoint`; instantiate and map via dependency injection, and register the discovery extension in `Program.cs`.

- [ ] **Step 4: Implement `ICurrentUser` from authenticated principal claims.**

Read `ClaimTypes.NameIdentifier`, return no identity for unauthenticated requests and never accept identity fields from request types.

- [ ] **Step 5: Verify common unit tests and build.**

Run `dotnet test tests/Unit/Unit.csproj --filter Common && dotnet build el.todo.slnx --no-restore`.
Expected: common tests pass and solution builds.

