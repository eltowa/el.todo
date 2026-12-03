### Task 3: Add EF Core identity/application persistence and migrations

**Files:**
- Modify: `Directory.Packages.props`
- Modify: `src/Api/Api.csproj`
- Create: `src/Api/Infrastructure/Persistence/AppDbContext.cs`
- Create: `src/Api/Infrastructure/Persistence/TodoDbContextFactory.cs`
- Create: `src/Api/Infrastructure/Persistence/Configurations/TodoItemConfiguration.cs`
- Create: `src/Api/Infrastructure/Persistence/Configurations/UserSessionConfiguration.cs`
- Create: `src/Api/Infrastructure/Persistence/Migrations/`
- Create: `src/Api/Domain/Todos/TodoItem.cs`
- Create: `src/Api/Domain/Todos/TodoStatus.cs`
- Create: `src/Api/Domain/Todos/TodoPriority.cs`
- Create: `src/Api/Infrastructure/Identity/TodoIdentityUser.cs`
- Create: `src/Api/Infrastructure/Identity/UserSession.cs`
- Test: `tests/Unit/Domain/TodoItemTests.cs`
- Test: `tests/Integration/Fixtures/PostgresApiFixture.cs`

**Interfaces:**
- Produces: `TodoIdentityUser`, `UserSession`, and `TodoItem` EF entities/mappings in the initial migration.
- Produces: `TodoItem.Create(ownerId,title,description,priority,dueAt,now)`.
- Produces: `TodoItem.UpdateTitle`, `UpdateDescription`, `UpdatePriority`, `UpdateDueAt`, `Start`, `Complete`, `Reopen`, `Archive`, `SoftDelete`, `Restore`.

- [ ] **Step 1: Write todo entity invariant tests first.**

Cover title length, required owner, illegal completed edit, complete once, reopen completed only, soft-delete/restore, restore retention and 30-day expiry.

- [ ] **Step 2: Implement todo domain entity and enums.**

Keep all public state mutation in entity methods; map enum values as text and expose a concurrency version property.

- [ ] **Step 3: Configure `AppDbContext` and persistence entities.**

Use PostgreSQL, `app` schema, snake_case conventions and the global soft-delete filter. Add only the EF design-time and naming-convention package references needed for migrations and snake_case model mapping, using centralized package versions compatible with the existing .NET 11 EF/Npgsql packages. Base `AppDbContext` on ASP.NET Identity's `IdentityDbContext<TodoIdentityUser, IdentityRole<Guid>, Guid>`. Configure `TodoIdentityUser`, `UserSession` and `TodoItem`; register `AppDbContext` with the configured PostgreSQL connection string in `Program.cs`. Authentication store/cookie registration is owned by Task 4.

- [ ] **Step 4: Create initial migration.**

Include Identity tables, `user_sessions`, `todo_items`, indexes and soft-delete/concurrency columns.

- [ ] **Step 5: Add PostgreSQL Testcontainers fixture.**

Start a real PostgreSQL container, apply migrations, and reset database state per test collection.

- [ ] **Step 6: Verify unit and fixture tests.**

Run `dotnet test tests/Unit/Unit.csproj --filter TodoItem && dotnet test tests/Integration/Integration.csproj --filter PostgresFixtureSmoke`.
Expected: invariant tests pass and fixture exposes a migrated PostgreSQL database.

