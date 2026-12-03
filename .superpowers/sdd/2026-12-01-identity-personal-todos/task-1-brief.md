### Task 1: Replace the weather scaffold with project structure and test projects

**Files:**
- Modify: `src/Api/Api.csproj`
- Modify: `src/Api/Program.cs`
- Modify: `src/Api/Api.http`
- Modify: `src/AppHost/AppHost.cs`
- Modify: `src/AppHost/AppHost.csproj`
- Modify: `el.todo.slnx`
- Create: `tests/Unit/Unit.csproj`
- Create: `tests/Integration/Integration.csproj`
- Create: `tests/Architecture/Architecture.csproj`
- Create: `Directory.Packages.props`
- Create: `tests/Directory.Build.props`

**Interfaces:**
- Produces: test project assemblies referenced by solution.

- [ ] **Step 1: Add the package manifest and test project declarations.**

Add EF Core PostgreSQL, Identity EF, OpenAPI, FluentValidation, Testcontainers, Respawn, xUnit and NetArchTest package references to centralized package management. Playwright is managed by the TypeScript E2E package in Task 8.

- [ ] **Step 2: Replace `Program.cs` with an application composition root.**

Create `builder`, register service defaults, OpenAPI, Identity, EF Core, antiforgery, endpoint discovery and hosted worker placeholders only where required. Build, map OpenAPI, health endpoints and endpoint implementations, then `app.Run()`.

Remove the obsolete weather forecast sample request from `src/Api/Api.http`.

- [ ] **Step 3: Add Aspire PostgreSQL resources and migrator wiring.**

Add a PostgreSQL resource named `todo-db` to AppHost and pass its connection string to the API. Do not run migrations automatically from API startup.

- [ ] **Step 4: Add test projects to the solution.**

Create Unit, Integration and Architecture projects and reference `src/Api/Api.csproj` where executable code is needed. The E2E project is TypeScript and is added in Task 8, not to the .NET solution.

- [ ] **Step 5: Verify restore/build.**

Run `dotnet restore el.todo.slnx && dotnet build el.todo.slnx --no-restore`.
Expected: solution restores and builds with no weather forecast references.

