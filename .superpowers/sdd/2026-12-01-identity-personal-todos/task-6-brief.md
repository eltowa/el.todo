### Task 6: Implement todo completion, reopen, delete and restore

**Files:**
- Create: `src/Api/Features/Todos/CompleteTodo/CompleteTodo.cs`
- Create: `src/Api/Features/Todos/ReopenTodo/ReopenTodo.cs`
- Create: `src/Api/Features/Todos/DeleteTodo/DeleteTodo.cs`
- Create: `src/Api/Features/Todos/RestoreTodo/RestoreTodo.cs`
- Test: `tests/Integration/Features/Todos/CompleteTodoTests.cs`
- Test: `tests/Integration/Features/Todos/ReopenTodoTests.cs`
- Test: `tests/Integration/Features/Todos/DeleteRestoreTodoTests.cs`

**Interfaces:**
- Produces: `POST /complete`, `POST /reopen`, `DELETE /{id}`, `POST /{id}/restore`.

- [ ] **Step 1: Write state-transition HTTP tests.**

Assert complete is idempotent, reopen completed only, delete is idempotent, restore at the exact 30-day boundary succeeds, restore just after 30 days returns 410, and another-user access remains 404.

- [ ] **Step 2: Implement transition handlers.**

Entity methods own legal transitions and return whether state changed; handlers persist once and return 200/204 as appropriate.

- [ ] **Step 3: Implement soft-delete and restore handlers.**

Soft delete writes deleted metadata and sets a retention expiry derived from `TimeProvider`; restore rejects expired deletion with 410.

- [ ] **Step 4: Verify state-transition integration tests.**

Run `dotnet test tests/Integration/Integration.csproj --filter TodoLifecycle`.
Expected: complete, reopen, delete and restore tests pass.

