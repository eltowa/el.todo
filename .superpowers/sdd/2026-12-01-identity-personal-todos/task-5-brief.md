### Task 5: Implement personal todo CRUD/list vertical slices

**Files:**
- Create: `src/Api/Features/Todos/CreateTodo/CreateTodo.cs`
- Create: `src/Api/Features/Todos/GetTodos/GetTodos.cs`
- Create: `src/Api/Features/Todos/GetTodo/GetTodo.cs`
- Create: `src/Api/Features/Todos/UpdateTodo/UpdateTodo.cs`
- Create: `src/Api/Services/ITodoAccess.cs`
- Create: `src/Api/Infrastructure/Security/TodoAccess.cs`
- Test: `tests/Integration/Features/Todos/CreateTodoTests.cs`
- Test: `tests/Integration/Features/Todos/GetTodosTests.cs`
- Test: `tests/Integration/Features/Todos/GetTodoTests.cs`
- Test: `tests/Integration/Features/Todos/UpdateTodoTests.cs`

**Interfaces:**
- Produces: `POST /api/v1/todos`, `GET /api/v1/todos`, `GET /api/v1/todos/{id}`, `PATCH /api/v1/todos/{id}`.
- Produces: `AccessDecision` values `Allowed`, `Hidden`, `Denied`.

- [ ] **Step 1: Write failing HTTP slice tests.**

Cover create/list/detail/update, title length 1–200, description length 0–10,000, other field validation, another-user 404, stale ETag 409 and missing If-Match 400.

- [ ] **Step 2: Implement `ITodoAccess` personal visibility rules.**

Owner-only access for personal todo scope: hidden resources return 404 before forbidden checks.

- [ ] **Step 3: Implement CreateTodo and GetTodos.**

Create uses the current user, 201 response and Location; list uses projected queries, filters, deterministic sort and `pageSize ≤ 100`.

- [ ] **Step 4: Implement GetTodo and UpdateTodo.**

Detail returns ETag; update requires `If-Match`, applies merge-patch semantics and returns the updated ETag. PATCH status may move only between `Pending` and `InProgress`; requesting `Completed` returns 400 `use_complete_endpoint`, while status changes from an already-completed todo return 409 `invalid_state_transition`. Use the dedicated reopen endpoint to leave `Completed`.

- [ ] **Step 5: Verify todo CRUD integration tests.**

Run `dotnet test tests/Integration/Integration.csproj --filter Todos`.
Expected: create, list, detail and update tests pass.

