# Remaining Product Scope — TDD Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use `superpowers:subagent-driven-development` (recommended) or `superpowers:executing-plans` to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.
>
> **Execution rule:** one task per implementer subagent. Each task gets a fresh implementer, then a task review (spec compliance + code quality), then the next task. Do not skip the review. Do not commit. Stage only.

**Goal:** Complete the remaining API scope of `el.todo` — Identity remainder, Todos remainder, Workspaces, Collaboration, Organization, Scheduling, Notifications, Reporting, Administration/Audit and Platform foundations — using the existing one-project vertical-slice architecture and TDD.

**Architecture:** One .NET 11 ASP.NET Core Minimal API in `src/Api`; one `AppDbContext`; PostgreSQL schema `app`; `IEndpoint` assembly-scanned slices; shared kernel in `Common`, `Domain`, `Services`, `Infrastructure`; same-transaction side effects through writers; time-driven work through claim-based hosted workers; no outbox, no per-module DbContext, no projections in the first release.

**Tech Stack:** .NET 11, ASP.NET Core Minimal APIs, ASP.NET Core Identity, EF Core PostgreSQL, Npgsql, NodaTime, FluentValidation, xUnit v3, Testcontainers, Respawn, WebApplicationFactory, NetArchTest, Playwright, .NET Aspire.

**Spec:** `docs/superpowers/specs/2026-12-02-remaining-api-modules-design.md`

**Starting state:** clean `dev` at commit `1fdc242`. The prior untracked workspace implementation was intentionally discarded. R1 Identity + personal Todos is committed and green. No new feature code exists.

---

## Global Constraints

- Target `net11.0`; PostgreSQL only; one database, one `app` schema, one `AppDbContext`.
- Use `Guid.CreateVersion7()` for new ids; clients never send ids for creation.
- Use `DateTimeOffset` UTC instants. Never call `DateTime.Now`, `DateTime.UtcNow` or `DateTimeOffset.UtcNow`; inject `TimeProvider`.
- Use NodaTime TZDB for recurrence and IANA zone validation. Do not use `TimeZoneInfo` for recurrence.
- Enums are stored as text with DB `CHECK` constraints; JSON uses PascalCase strings.
- All routes are under `/api/v1`. Every endpoint has `.RequireAuthorization()` or `.AllowAnonymous()`.
- Every authenticated state-changing route validates antiforgery and returns `400 antiforgery_invalid` on failure.
- Hidden resources return `404`; visible unauthorized resources return `403`.
- RFC 9457 problem details with stable `code`, safe `detail`, optional `errors`, and `correlationId`.
- Pagination: `page >= 1`, `pageSize` default 25, max 100; above 100 is `400`, not clamped; every sort ends with `id`.
- Mutable aggregate roots expose `Version` mapped to `xmin` and `ETag: W/"<xmin>"`; `PATCH`/`PUT` require `If-Match`.
- One `SaveChangesAsync` per successful mutating handler. Set-based SQL is wrapped in `InTransactionAsync`.
- Writers (`IActivityWriter`, `IAuditWriter`, `INotificationWriter`, `IEmailQueue`, `IReminderScheduler`) never call `SaveChangesAsync`.
- No secrets, passwords, tokens, comment bodies, email bodies or protected payloads in logs or audit `data`.
- `IgnoreQueryFilters()` is allow-listed only in todo delete/restore and retention/worker queries; any new use needs an architecture-test update and review.
- Integration tests use `DOCKER_HOST=unix:///run/user/1000/podman/podman.sock`.
- **No commits.** Every task ends with `git add -A` (stage only) and verification output. If a task is not green, do not stage it.
- **TDD iron law:** no production code without a failing test first. Write the test, run it, observe the expected failure, then implement.

## Review Focus

- Cross-tenant leakage: every list/read/export starts from `ITodoAccess.VisibleTo` or an explicit membership check.
- Antiforgery: every new mutating route is covered by a security sweep.
- Concurrency: stale ETag gives `409`; repeated idempotent transitions write no duplicate side effects.
- Time: DST golden tests; reminder cancellation after commit; recurrence dedupe under two workers.
- Transactionality: activity, audit, notification and email rows commit with the business row.
- Authorization: role matrix, hidden-vs-forbidden behavior, last-owner and last-admin guards.
- Migration safety: expand/contract, backfills, smoke test asserts discovered == applied migrations.
- OpenAPI: snapshot regenerated and reviewed after every release phase.

## Definition of Done for Every Task

1. Failing test written and observed failing for the right reason.
2. Minimal production code written.
3. Targeted unit/integration test passes.
4. `dotnet build el.todo.slnx --no-restore` passes.
5. Architecture tests pass.
6. New routes are in the OpenAPI snapshot when the task adds routes.
7. No wall-clock calls, public entity setters, feature-to-feature references, or missing authorization metadata.
8. Changes staged with `git add -A`; no commit.

## Release Map

| Phase | Scope | Exit gate |
| --- | --- | --- |
| R2 | Schema expand, shared kernel, R1 retrofit, Identity remainder, Workspaces, Collaboration, Organization, Todo remainder, Notifications core | R2 integration, security, concurrency and R1 regression green |
| R3 | External auth, recurrence, reminders, workers | DST golden tests and two-worker dedupe green |
| R4 | Reporting, Admin/Audit, retention, CSV | Dashboard/report/admin/audit tests green |
| R5 | Operational hardening (outside this plan) | Load, backup/restore, pen-test |

---

# Phase R2 — Team Collaboration and Foundations

## Task 0: Re-verify the clean baseline

**Files:** none.

**Interfaces:** none.

- [ ] **Step 1: Confirm the tree and HEAD.**

Run:
```bash
git status --short
git log -1 --oneline
```
Expected: clean tree; HEAD `1fdc242`.

- [ ] **Step 2: Run baseline tests.**

Run:
```bash
dotnet test tests/Unit/Unit.csproj --no-restore --verbosity quiet
dotnet test tests/Architecture/Architecture.csproj --no-restore --verbosity quiet
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --verbosity quiet
```
Expected: Unit 36/36, Architecture 9/9, Integration 44/44 (or the current committed counts). Record exact output in the task report.

- [ ] **Step 3: Do not stage anything.**

If the tree is not clean, stop and report; do not delete user work.

---

## Task 1: Expand the database schema and migration

**Files:**
- Modify: `src/Api/Infrastructure/Persistence/AppDbContext.cs`
- Create: `src/Api/Domain/Identity/SecurityAuditEvent.cs`
- Create: `src/Api/Domain/Workspaces/Workspace.cs`
- Create: `src/Api/Domain/Workspaces/WorkspaceMember.cs`
- Create: `src/Api/Domain/Workspaces/WorkspaceInvitation.cs`
- Create: `src/Api/Domain/Workspaces/WorkspaceAuditEvent.cs`
- Create: `src/Api/Domain/Workspaces/WorkspaceRole.cs`
- Create: `src/Api/Domain/Workspaces/WorkspaceStatus.cs`
- Create: `src/Api/Domain/Workspaces/WorkspaceMemberStatus.cs`
- Create: `src/Api/Domain/Workspaces/InvitationStatus.cs`
- Create: `src/Api/Domain/Organization/Category.cs`
- Create: `src/Api/Domain/Organization/Tag.cs`
- Create: `src/Api/Domain/Organization/TodoTag.cs`
- Create: `src/Api/Domain/Organization/OrganizationScope.cs`
- Create: `src/Api/Domain/Todos/Subtask.cs`
- Create: `src/Api/Domain/Collaboration/TodoAssignee.cs`
- Create: `src/Api/Domain/Collaboration/TodoComment.cs`
- Create: `src/Api/Domain/Collaboration/TodoCommentRevision.cs`
- Create: `src/Api/Domain/Collaboration/TodoWatcher.cs`
- Create: `src/Api/Domain/Collaboration/TodoActivity.cs`
- Create: `src/Api/Domain/Collaboration/ActivityType.cs`
- Create: `src/Api/Domain/Notifications/Notification.cs`
- Create: `src/Api/Domain/Notifications/NotificationPreference.cs`
- Create: `src/Api/Domain/Notifications/EmailDelivery.cs`
- Create: `src/Api/Domain/Notifications/NotificationCategory.cs`
- Create: `src/Api/Domain/Notifications/EmailDeliveryStatus.cs`
- Create: `src/Api/Domain/Notifications/IdempotencyKey.cs`
- Create: `src/Api/Domain/Scheduling/RecurrenceRule.cs`
- Create: `src/Api/Domain/Scheduling/ScheduledOccurrence.cs`
- Create: `src/Api/Domain/Scheduling/Reminder.cs`
- Create: `src/Api/Domain/Scheduling/RecurrenceFrequency.cs`
- Create: `src/Api/Domain/Scheduling/GenerationPolicy.cs`
- Create: `src/Api/Domain/Scheduling/ReminderKind.cs`
- Create: `src/Api/Domain/Scheduling/ReminderStatus.cs`
- Create: `src/Api/Infrastructure/Persistence/Configurations/*.cs` (one per entity)
- Modify: `src/Api/Domain/Todos/TodoItem.cs` (add workspace/category/occurrence fields and methods)
- Modify: `src/Api/Infrastructure/Identity/TodoIdentityUser.cs` (add profile/status/anonymization columns and guarded transitions)
- Create: `src/Api/Infrastructure/Persistence/Migrations/<timestamp>_RemainingScopeSchema.cs`
- Create: `src/Api/Infrastructure/Persistence/Migrations/<timestamp>_RemainingScopeIndexes.cs`
- Create: `src/Api/Infrastructure/Persistence/Migrations/<timestamp>_BackfillDisplayNames.cs`
- Test: `tests/Unit/Domain/WorkspaceTests.cs`
- Test: `tests/Unit/Domain/OrganizationTests.cs`
- Test: `tests/Unit/Domain/SchedulingTests.cs`
- Test: `tests/Unit/Domain/CollaborationTests.cs`
- Test: `tests/Unit/Domain/NotificationTests.cs`
- Test: `tests/Unit/Infrastructure/TodoIdentityUserTests.cs`
- Test: `tests/Integration/Features/Workspaces/WorkspacePersistenceTests.cs`
- Test: `tests/Integration/Fixtures/PostgresFixtureSmokeTests.cs` (extend)

**Interfaces:**
- Produces all tables, indexes and constraints in spec §5.
- Produces entity factories with private setters and UUIDv7 ids.
- Produces `AppDbContext` DbSets for every new aggregate.
- Produces three migrations: additive schema/constraints/FKs, non-transactional concurrent `todo_items` indexes, and the batched `display_name` backfill.
- Produces a model snapshot that matches the current model.
- Documents two accepted limitations: §13.2.2 workspace-ownership repair is a prototype-upgrade migration and is out of scope here; insert-only audit enforcement requires a non-owner application role, which the deployment must provision.

- [ ] **Step 1: Write failing entity invariant tests.**

Cover at minimum: workspace name/description limits, one-owner invariant, member status/ended-at pairing, invitation pending/expiry, category/tag name/color/scope, subtask title/order, comment body/mentions, recurrence validation, reminder kind/offset/future time, notification dedupe key shape, and `TodoItem` workspace/category assignment.

Run:
```bash
dotnet test tests/Unit/Unit.csproj --no-restore --filter "FullyQualifiedName~Workspace|FullyQualifiedName~Organization|FullyQualifiedName~Scheduling"
```
Expected: fail because types do not exist.

- [ ] **Step 2: Implement entities and enums.**

Follow R1 conventions: private setters, static `Create`, methods returning `bool` for idempotent transitions, `ErrorOr<T>` for validation where the entity is public API, and no EF/ASP.NET dependencies in `Domain`.

- [ ] **Step 3: Add EF configurations and `AppDbContext` DbSets.**

Use `app` schema, snake_case, text enums, `jsonb` payloads, `xmin` on mutable roots, filtered unique indexes, and `DeleteBehavior` rules from spec §5. Do not add global query filters to new tables unless the spec says so.

- [ ] **Step 4: Generate the schema migration.**

Run:
```bash
dotnet ef migrations add RemainingScopeSchema \
  --project src/Api/Api.csproj \
  --startup-project src/Api/Api.csproj \
  --context AppDbContext \
  --output-dir Infrastructure/Persistence/Migrations
```
Keep table/column/constraint work in this migration. Add the three `todo_items` foreign keys by hand as `NOT VALID` with the spec names `fk_todo_workspace`, `fk_todo_category` and `fk_todo_rule`; do not validate them until M-11. Do not put `todo_items` index DDL or the `display_name` backfill in this migration.

- [ ] **Step 5: Add the concurrent-index migration.**

Create `RemainingScopeIndexes` and use one `migrationBuilder.Sql(..., suppressTransaction: true)` per statement. Use `DROP INDEX CONCURRENTLY` for the four R1 indexes and `CREATE [UNIQUE] INDEX CONCURRENTLY` for `ix_todo_personal`, `ix_todo_due`, `ix_todo_completed`, `ix_todo_deleted`, `ix_todo_workspace`, `ix_todo_ws_owner`, `ix_todo_category`, `ix_todo_archived`, `ux_todo_occurrence` and `ix_todo_search`. The `Down` drops the new indexes concurrently and restores the R1 definitions.

- [ ] **Step 6: Add the batched backfill migration.**

Create `BackfillDisplayNames` for the §13.2.1 `display_name` backfill. Keep it batched and idempotent. Its `Down` is a documented forward-only no-op.

- [ ] **Step 7: Extend the fixture smoke test.**

Assert discovered migrations == applied migrations; apply twice and assert the second run is a no-op; assert the key tables and indexes exist (`workspaces`, `workspace_members`, `categories`, `todo_comments`, `recurrence_rules`, `reminders`, `notifications`, `email_deliveries`, `security_audit_events`, `ux_subtask_sort`, the `todo_items` indexes and the GIN search index); and assert `ux_wm_one_owner`, `ux_wi_pending`, `ux_todo_occurrence`, `ux_rem_dedupe` and `ux_notif_dedupe` reject duplicates.

Run:
```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --filter PostgresFixtureSmoke
```
Expected: pass.

- [ ] **Step 8: Verify and stage.**

Run:
```bash
dotnet test tests/Unit/Unit.csproj --no-restore --verbosity quiet
dotnet test tests/Architecture/Architecture.csproj --no-restore --verbosity quiet
dotnet build el.todo.slnx --no-restore --verbosity quiet
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --verbosity quiet
dotnet ef migrations has-pending-model-changes --project src/Api/Api.csproj --startup-project src/Api/Api.csproj --context AppDbContext
git add -A
```
Expected: Unit 106/106, Architecture 9/9, Integration 52/52, no pending model changes, staged only.

---

## Task 2: Build the shared kernel

**Files:**
- Create: `src/Api/Common/Paging/PageRequest.cs`
- Create: `src/Api/Common/Paging/PagedResponse.cs`
- Create: `src/Api/Common/Paging/QueryablePagingExtensions.cs`
- Create: `src/Api/Common/Http/AntiforgeryFilter.cs`
- Create: `src/Api/Common/Http/RateLimitPolicies.cs`
- Create: `src/Api/Common/Time/IClockZoneResolver.cs`
- Create: `src/Api/Common/Time/NodaTimeClockZoneResolver.cs`
- Modify: `src/Api/Services/ICurrentUser.cs`
- Modify: `src/Api/Infrastructure/Security/CurrentUser.cs`
- Create: `src/Api/Services/Workspaces/IWorkspaceAccess.cs`
- Create: `src/Api/Services/Workspaces/WorkspacePermission.cs`
- Create: `src/Api/Infrastructure/Security/WorkspaceAccess.cs`
- Create: `src/Api/Services/Workspaces/RolePermissions.cs`
- Modify: `src/Api/Services/ITodoAccess.cs`
- Modify: `src/Api/Infrastructure/Security/TodoAccess.cs`
- Create: `src/Api/Services/Collaboration/IActivityWriter.cs`
- Create: `src/Api/Infrastructure/Collaboration/ActivityWriter.cs`
- Create: `src/Api/Services/IAuditWriter.cs`
- Create: `src/Api/Infrastructure/Audit/AuditWriter.cs`
- Create: `src/Api/Services/Notifications/IEmailQueue.cs`
- Create: `src/Api/Services/Notifications/INotificationWriter.cs`
- Create: `src/Api/Services/Notifications/NotificationDraft.cs`
- Create: `src/Api/Infrastructure/Notifications/EmailQueue.cs`
- Create: `src/Api/Infrastructure/Notifications/NotificationWriter.cs`
- Create: `src/Api/Services/Scheduling/IReminderScheduler.cs`
- Create: `src/Api/Services/Scheduling/IRecurrenceCalculator.cs`
- Create: `src/Api/Infrastructure/Scheduling/ReminderScheduler.cs`
- Create: `src/Api/Infrastructure/Scheduling/RecurrenceCalculator.cs`
- Modify: `src/Api/Program.cs`
- Test: `tests/Unit/Common/PagingTests.cs`
- Test: `tests/Unit/Security/RolePermissionsTests.cs`
- Test: `tests/Unit/Security/TodoAccessTests.cs`
- Test: `tests/Unit/Notifications/NotificationWriterTests.cs`
- Test: `tests/Unit/Scheduling/RecurrenceCalculatorTests.cs`

**Interfaces:**
- Produces `PageRequest`, `PagedResponse<T>`, `ToPagedAsync`.
- Produces `AntiforgeryFilter` returning `400 antiforgery_invalid`.
- Produces `ICurrentUser` additive members: `SessionId`, `Email`, `TimeZoneId`, `Locale`, `GlobalRoles`, `HasMfa`.
- Produces `IWorkspaceAccess` with `GetMembershipAsync`, `Has`, `ActiveWorkspaceIds`.
- Produces `ITodoAccess` with `Evaluate`, `GetAsync`, `VisibleTo`; keep obsolete `GetAccess` until Task 3.
- Produces writers that only add entities and never save.
- Produces `RecurrenceCalculator` golden behavior; no DB access.

- [ ] **Step 1: Write failing shared-kernel tests.**

Test paging defaults/limits, role matrix, hidden-vs-forbidden decisions, `VisibleTo` SQL shape via integration, notification dedupe/preference behavior, and recurrence golden dates in `America/New_York`, `Europe/London`, `Australia/Lord_Howe`, `Asia/Ho_Chi_Minh`.

Run:
```bash
dotnet test tests/Unit/Unit.csproj --no-restore --filter "FullyQualifiedName~Paging|FullyQualifiedName~RolePermissions|FullyQualifiedName~TodoAccess|FullyQualifiedName~NotificationWriter|FullyQualifiedName~RecurrenceCalculator"
```
Expected: fail.

- [ ] **Step 2: Implement paging and antiforgery/rate-limit helpers.**

`PageRequest` validates `page >= 1` and `1 <= pageSize <= 100`. `AntiforgeryFilter` catches `AntiforgeryValidationException` and maps to `antiforgery_invalid`.

- [ ] **Step 3: Implement access services and role permissions.**

`WorkspaceAccess` reads membership live; archived workspaces deny all mutations except delete; deleted workspaces return null. `TodoAccess.VisibleTo` implements the exact predicate in spec §4.3, including Guest-assigned-only.

- [ ] **Step 4: Implement writers.**

`ActivityWriter` and `AuditWriter` add rows only. `NotificationWriter` applies preferences, dedupes by `(recipient, source_key, category)`, stores composed title/body, and enqueues email when enabled. `EmailQueue` adds `email_deliveries` only.

- [ ] **Step 5: Implement recurrence calculator.**

Use NodaTime; occurrence `n` is computed from the rule start, not the previous occurrence. Cover daily, weekly with multiple weekdays, monthly with clamp/`-1`, yearly with Feb 29, DST gap/ambiguity.

- [ ] **Step 6: Register services in `Program.cs` and verify.**

Run:
```bash
dotnet test tests/Unit/Unit.csproj --no-restore --filter "FullyQualifiedName~Paging|FullyQualifiedName~RolePermissions|FullyQualifiedName~TodoAccess|FullyQualifiedName~NotificationWriter|FullyQualifiedName~RecurrenceCalculator"
dotnet build el.todo.slnx --no-restore --verbosity quiet
git add -A
```
Expected: green.

---

## Task 3: Retrofit R1 todo authorization, visibility and audit

**Files:**
- Modify: `src/Api/Features/Todos/CreateTodo/CreateTodo.cs`
- Modify: `src/Api/Features/Todos/GetTodos/GetTodos.cs`
- Modify: `src/Api/Features/Todos/GetTodo/GetTodo.cs`
- Modify: `src/Api/Features/Todos/UpdateTodo/UpdateTodo.cs`
- Modify: `src/Api/Features/Todos/CompleteTodo/CompleteTodo.cs`
- Modify: `src/Api/Features/Todos/ReopenTodo/ReopenTodo.cs`
- Modify: `src/Api/Features/Todos/DeleteTodo/DeleteTodo.cs`
- Modify: `src/Api/Features/Todos/RestoreTodo/RestoreTodo.cs`
- Modify: `src/Api/Domain/Todos/TodoItem.cs`
- Test: `tests/Integration/Features/Todos/WorkspaceTodoTests.cs`
- Test: `tests/Integration/Security/AuthorizationSweepTests.cs` (extend)
- Test: `tests/Integration/Security/CsrfTests.cs` (extend)
- Test: `tests/Unit/Domain/TodoItemTests.cs` (extend)

**Interfaces:**
- `CreateTodo` accepts `workspaceId` and `categoryId`; workspace todo requires active membership and `TodoCreate`; archived workspace → `409 workspace_archived`.
- `GetTodos` starts from `VisibleTo`; adds `scope`, `workspaceId`, `state`, multi-value `status`/`priority`, `overdue`, `categoryId`, `tagId[]`, `tagMode`, `assignedToMe`; search is `to_tsvector('simple', title || ' ' || coalesce(description,'')) @@ websearch_to_tsquery('simple', q)` with `q` ≤ 100 characters, using the `ix_todo_search` GIN index.
- `GetTodo` uses `GetAsync`; hidden → 404.
- Mutations use `Edit`/`Delete` decisions; archived todo/workspace → `409 workspace_archived`/`409 todo_archived`.
- An archived todo keeps `Delete`/`Restore` for callers who could delete it (spec §10.2.6); only other mutations return `409 todo_archived`.
- `Complete`/`Reopen`/`Delete`/`Restore` call reminder hooks and activity writer; side effects only on `true`.
- `UpdateTodo` rejects `workspaceId` changes with `400 workspace_immutable`; validates category scope; calls `OnTodoDueChangedAsync`.
- Removes the obsolete `ITodoAccess.GetAccess`; the retrofit leaves exactly one todo authorization path.

- [ ] **Step 1: Write failing workspace-todo tests.**

Cover: personal list excludes workspace todos; workspace member sees workspace todos; Guest sees only assigned; non-member gets 404; create in archived workspace 409; personal todo cannot be moved; hidden personal todo 404; cross-user update/complete/delete 404; stale ETag 409; duplicate complete writes one activity row.

Run:
```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --filter "FullyQualifiedName~WorkspaceTodo|FullyQualifiedName~AuthorizationSweep"
```
Expected: fail.

- [ ] **Step 2: Extend `TodoItem` for workspace/category/occurrence.**

Add factory parameters/overload without changing existing R1 semantics. Add `AssignWorkspace`, `AssignCategory`, `ClearCategory`, `SetRecurrence`, `SetOccurrenceNumber`, and immutable workspace guard.

- [ ] **Step 3: Retrofit handlers one at a time.**

After each handler, run its focused integration test. Do not batch all handlers before testing.

- [ ] **Step 4: Extend security sweeps.**

Add every workspace todo route to CSRF and authorization sweeps. Assert hidden resources are 404 and visible denied resources are 403.

- [ ] **Step 5: Verify and stage.**

Run:
```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --filter "FullyQualifiedName~Todos|FullyQualifiedName~AuthorizationSweep|FullyQualifiedName~Csrf"
dotnet test tests/Architecture/Architecture.csproj --no-restore --verbosity quiet
git add -A
```

---

## Task 4: Complete the Identity remainder

**Files:**
- Create: `src/Api/Features/Identity/ResendEmailConfirmation/ResendEmailConfirmation.cs`
- Create: `src/Api/Features/Identity/Profile/GetProfile.cs`
- Create: `src/Api/Features/Identity/Profile/UpdateProfile.cs`
- Create: `src/Api/Features/Identity/Profile/UpdatePreferences.cs`
- Create: `src/Api/Features/Identity/Profile/ChangeEmail.cs`
- Create: `src/Api/Features/Identity/Profile/ConfirmEmailChange.cs`
- Create: `src/Api/Features/Identity/Mfa/SetupMfa.cs`
- Create: `src/Api/Features/Identity/Mfa/EnableMfa.cs`
- Create: `src/Api/Features/Identity/Mfa/DisableMfa.cs`
- Create: `src/Api/Features/Identity/Mfa/GenerateRecoveryCodes.cs`
- Create: `src/Api/Features/Identity/Sessions/GetSessions.cs`
- Create: `src/Api/Features/Identity/Sessions/RevokeSession.cs`
- Create: `src/Api/Features/Identity/Sessions/RevokeOtherSessions.cs`
- Create: `src/Api/Features/Identity/Account/DeleteAccount.cs`
- Create: `src/Api/Features/Identity/Account/CancelAccountDeletion.cs`
- Modify: `src/Api/Features/Identity/Login/Login.cs` (MFA branch)
- Modify: `src/Api/Features/Identity/ChangePassword/ChangePassword.cs`
- Modify: `src/Api/Features/Identity/ResetPassword/ResetPassword.cs`
- Modify: `src/Api/Features/Identity/RegisterUser/RegisterUser.cs` (optional invitation token)
- Create: `src/Api/Services/Identity/ISessionService.cs`
- Create: `src/Api/Services/Identity/IAccountService.cs`
- Create: `src/Api/Infrastructure/Identity/SessionService.cs`
- Create: `src/Api/Infrastructure/Identity/AccountService.cs`
- Create: `src/Api/Infrastructure/Identity/RecoveryCodeService.cs`
- Test: `tests/Integration/Features/Identity/IdentityRemainderTests.cs`
- Test: `tests/Unit/Features/Identity/IdentityRemainderValidatorTests.cs`

**Interfaces:**
- Routes in spec §6.1.
- MFA uses Identity authenticator token providers; recovery codes are hashed and single-use.
- Session revocation updates `user_sessions.revoked_at` and rejects the `sid` on the next request.
- Account deletion is refused while the user owns active workspaces (`409 owns_workspaces`); otherwise starts a 30-day grace period.
- Email change requires confirmation of the new address.
- `ChangePassword`/`ResetPassword` revoke other sessions and write security audit rows.
- Implemented in this increment: resend confirmation, profile get/update, preferences, email change/confirm, MFA setup/enable/recovery-codes/disable, session list/revoke/revoke-others, account delete/cancel, `ISessionService`, and audit writes on Register/Confirm/Login/Logout/ChangePassword/ResetPassword/RequestPasswordReset. MFA and email-change operations refresh the current session's security stamp so the caller stays signed in.
- **Deferred within Task 4:** the MFA partial-ticket login flow — `POST /auth/login` returning `MfaRequired`, `POST /auth/login/mfa`, and `POST /auth/login/recovery-code`. It needs explicit two-factor cookie-scheme plumbing on top of the custom `sid` cookie; track it as an open item before the R2 gate.

- [ ] **Step 1: Write failing Identity remainder tests.**

Cover: resend confirmation, profile update, preferences, email change, MFA setup/enable/login/disable, recovery-code login, session list/revoke, delete account with/without owned workspaces, audit rows, and 401/403/404 behavior.

- [ ] **Step 2: Implement services and slices incrementally.**

Implement one slice, run its focused test, then move on. Use `IEmailQueue` for confirmation/reset/security emails; never log tokens.

- [ ] **Step 3: Retrofit session invalidation and audit into R1 password/login flows.**

Add tests that a password change/reset invalidates other sessions and writes exactly one audit row.

- [ ] **Step 4: Verify and stage.**

Run:
```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --filter "FullyQualifiedName~Identity"
dotnet test tests/Unit/Unit.csproj --no-restore --filter "FullyQualifiedName~Identity"
git add -A
```

---

## Task 5: Implement workspace lifecycle

**Files:**
- Create: `src/Api/Features/Workspaces/_Shared/WorkspaceContracts.cs`
- Create: `src/Api/Features/Workspaces/WorkspaceLifecycle/WorkspaceLifecycle.cs`
- Create: `src/Api/Infrastructure/Workspaces/WorkspaceAuditWriter.cs`
- Test: `tests/Integration/Features/Workspaces/WorkspaceLifecycleTests.cs`
- Test: `tests/Integration/Features/Workspaces/WorkspaceAuditTests.cs`

**Interfaces:**
- `POST /workspaces` 201; `GET /workspaces` paged; `GET /workspaces/{id}`; `GET /workspaces/{id}/me`; `PATCH` + `If-Match`; `POST /{id}/archive`; `DELETE /{id}` with `{confirmName}`; `POST /{id}/transfer-ownership`; `GET /{id}/audit-events` (R4 read route may be added later, table written now).
- Owner limit 20; duplicate names allowed; archive is idempotent; delete is a single transaction cascading to todos, reminders, rules, categories, tags, invitations and assignments.
- Archived workspace: reads allowed, mutations denied except delete.
- Audit events: `WorkspaceCreated`, `WorkspaceUpdated`, `WorkspaceArchived`, `WorkspaceDeleted`, `OwnershipTransferred`.

- [ ] **Step 1: Write failing lifecycle tests.**

Cover: creator is Owner; empty name 400; limit 409; duplicate names allowed; archive; delete confirmation mismatch 400; delete hides workspace/todos immediately; transfer leaves exactly one Owner; non-member 404; stale ETag 409; audit rows.

- [ ] **Step 2: Implement lifecycle slices.**

Use `IWorkspaceAccess`, `IAuditWriter`, `ITimeProvider`, `InTransactionAsync` for delete. Set `ETag` on update/get.

- [ ] **Step 3: Verify and stage.**

Run:
```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --filter "FullyQualifiedName~WorkspaceLifecycle"
git add -A
```

---

## Task 6: Implement members and invitations

**Files:**
- Create: `src/Api/Features/Workspaces/WorkspaceMembers/WorkspaceMembers.cs`
- Create: `src/Api/Features/Workspaces/WorkspaceInvitations/WorkspaceInvitations.cs`
- Create: `src/Api/Infrastructure/Workspaces/InvitationTokenService.cs`
- Modify: `src/Api/Program.cs` (register handlers and invitation sender)
- Test: `tests/Integration/Features/Workspaces/MemberTests.cs`
- Test: `tests/Integration/Features/Workspaces/InvitationTests.cs`
- Test: `tests/Unit/Workspaces/InvitationTokenTests.cs`

**Interfaces:**
- `GET /workspaces/{id}/members` paged; `PATCH/DELETE /members/{userId}`; `POST /{id}/leave`.
- `POST /{id}/invitations`; `GET /{id}/invitations`; `DELETE /{id}/invitations/{invId}`; `POST .../{invId}/resend`; `GET /me/invitations`; `POST /invitations/preview`; `POST /invitations/accept`; `POST /invitations/reject`.
- Token: 32 random bytes base64url, store SHA-256 only, 7-day expiry.
- Admin may invite Member/Guest only; Member cannot invite; Owner can invite Admin.
- Accept requires confirmed email and matching normalized email; repeat accept by same user is 200; parallel accepts create one membership.
- Remove/leave clear assignments, watchers and reminders; owner cannot leave without transfer.

- [ ] **Step 1: Write failing member/invitation tests.**

Cover every error code in spec §10.4 and the parallel-accept case.

- [ ] **Step 2: Implement member slices.**

Use set-based SQL for cascade cleanup inside one transaction.

- [ ] **Step 3: Implement invitation slices.**

Use `IEmailQueue` for the invitation email; never return the token from management routes. Preview is anonymous and rate-limited.

- [ ] **Step 4: Verify and stage.**

Run:
```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --filter "FullyQualifiedName~Member|FullyQualifiedName~Invitation"
git add -A
```

---

## Task 7: Implement collaboration

**Files:**
- Create: `src/Api/Features/Collaboration/Assignments/Assignments.cs`
- Create: `src/Api/Features/Collaboration/AssignedTodos/GetAssignedTodos.cs`
- Create: `src/Api/Features/Collaboration/Comments/Comments.cs`
- Create: `src/Api/Features/Collaboration/Activity/GetTodoActivity.cs`
- Create: `src/Api/Features/Collaboration/Watchers/WatchTodo.cs`
- Modify: `src/Api/Features/Todos/CompleteTodo/CompleteTodo.cs` (watcher notifications)
- Test: `tests/Integration/Features/Collaboration/AssignmentTests.cs`
- Test: `tests/Integration/Features/Collaboration/CommentTests.cs`
- Test: `tests/Integration/Features/Collaboration/ActivityTests.cs`
- Test: `tests/Integration/Features/Collaboration/WatcherTests.cs`

**Interfaces:**
- `POST/DELETE /todos/{id}/assignees[/{userId}]`; `GET /me/assigned-todos`.
- `POST/GET /todos/{id}/comments`; `PATCH/DELETE /todos/{id}/comments/{cid}`.
- `GET /todos/{id}/activity`; `PUT/DELETE /todos/{id}/watch`.
- Personal todo assignment → 400 `personal_todo_not_assignable`.
- Max 10 active assignees; assignee must be active workspace member.
- Comment body 1–5000; max 20 mentions; mentions must be active members who can view the todo.
- Comment edits store a revision; only new mentions notify.
- Author never receives their own notification.
- Guests see only assigned todos and may comment on them.

- [ ] **Step 1: Write failing collaboration tests.**

Cover happy path, self-assignment no notification, non-member assignee, personal todo, Guest visibility before/after assignment, comment edit permissions, revision row, new-mention-only notification, author exclusion, watch/unwatch, activity order.

- [ ] **Step 2: Implement assignments and assigned feed.**

Use `VisibleTo` for the feed and `ITodoAccess` for mutations.

- [ ] **Step 3: Implement comments and activity.**

Use `IActivityWriter` and `INotificationWriter`; one save per handler.

- [ ] **Step 4: Implement watchers and completion notification.**

`CompleteTodo` notifies watchers except the actor, email off by default.

- [ ] **Step 5: Verify and stage.**

Run:
```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --filter "FullyQualifiedName~Collaboration|FullyQualifiedName~Comment|FullyQualifiedName~Assign"
git add -A
```

---

## Task 8: Implement organization (categories, tags, todo tags)

**Files:**
- Create: `src/Api/Features/Organization/Categories/Categories.cs`
- Create: `src/Api/Features/Organization/Tags/Tags.cs`
- Create: `src/Api/Features/Organization/TodoTags/TodoTags.cs`
- Modify: `src/Api/Features/Todos/GetTodos/GetTodos.cs` (category/tag filters)
- Test: `tests/Integration/Features/Organization/CategoryTests.cs`
- Test: `tests/Integration/Features/Organization/TagTests.cs`
- Test: `tests/Integration/Features/Organization/TodoTagTests.cs`

**Interfaces:**
- `POST/GET /categories`, `PATCH/DELETE /categories/{id}`; same for `/tags`.
- Name 1–50 trimmed; color `#RRGGBB`; scope derived from optional `workspaceId`.
- Personal scope: caller only. Workspace scope: `OrganizationManage`.
- Case-insensitive duplicate in same scope → 409 `duplicate_name`.
- Limits 100 categories / 200 tags per scope.
- Update requires `If-Match`; scope immutable.
- Delete category soft-deletes and clears `todo_items.category_id`; delete tag soft-deletes and removes `todo_tags`.
- Assign/remove tag: todo edit permission; scope must match; max 20 tags; idempotent.

- [ ] **Step 1: Write failing organization tests.**

Cover duplicate case-insensitive, cross-scope rejection, delete clears category, scope mismatch, 20-tag limit, Member cannot create workspace tag, Admin can, filter by category/tag.

- [ ] **Step 2: Implement category/tag slices and filters.**

- [ ] **Step 3: Verify and stage.**

Run:
```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --filter "FullyQualifiedName~Category|FullyQualifiedName~Tag"
git add -A
```

---

## Task 9: Implement todo remainder (archive, subtasks, bulk, saved-view deferral)

**Files:**
- Create: `src/Api/Features/Todos/Archive/ArchiveTodo.cs`
- Create: `src/Api/Features/Todos/Subtasks/Subtasks.cs`
- Create: `src/Api/Features/Todos/Bulk/BulkUpdateTodos.cs`
- Modify: `src/Api/Features/Todos/GetTodos/GetTodos.cs` (state/archive)
- Modify: `src/Api/Features/Todos/GetTodo/GetTodo.cs` (subtask projection)
- Test: `tests/Integration/Features/Todos/ArchiveTodoTests.cs`
- Test: `tests/Integration/Features/Todos/SubtaskTests.cs`
- Test: `tests/Integration/Features/Todos/BulkUpdateTests.cs`

**Interfaces:**
- `POST /todos/{id}/archive`, `/unarchive`; archived todos are read-only and excluded from active lists/reminders.
- `POST/GET/PATCH/DELETE /todos/{id}/subtasks[/{sid}]`; max 100; completing all subtasks does not complete parent.
- `PUT /todos/{id}/subtasks/order`; body must contain exactly parent ids; 400 `ids_mismatch`.
- `POST /todos/bulk`; max 100; all-or-nothing; per-item authorization; no workspace moves.
- Saved views/duplicate are `DEF` and must not expose routes.

- [ ] **Step 1: Write failing tests.**

Cover archive/unarchive, archived mutation 409, subtask limits, reorder mismatch, bulk mixed authorization 403/404, bulk atomicity, saved-view route absent.

- [ ] **Step 2: Implement slices.**

- [ ] **Step 3: Verify and stage.**

Run:
```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --filter "FullyQualifiedName~Archive|FullyQualifiedName~Subtask|FullyQualifiedName~Bulk"
git add -A
```

---

## Task 10: Implement notifications core and email worker

**Files:**
- Create: `src/Api/Features/Notifications/Inbox/NotificationsInbox.cs`
- Create: `src/Api/Features/Notifications/Preferences/NotificationPreferences.cs`
- Create: `src/Api/Features/Notifications/Workers/ProcessEmailQueue.cs`
- Create: `src/Api/Features/Notifications/Workers/ExpireInvitations.cs`
- Create: `src/Api/Infrastructure/Notifications/EmailTemplateRenderer.cs`
- Create: `src/Api/Infrastructure/Notifications/EmailProvider.cs`
- Create: `src/Api/Infrastructure/Notifications/EmailPayloadProtector.cs`
- Modify: `src/Api/Program.cs` (worker registration, `Hosting:Role`)
- Test: `tests/Integration/Features/Notifications/NotificationTests.cs`
- Test: `tests/Integration/Features/Notifications/EmailQueueTests.cs`
- Test: `tests/Unit/Notifications/EmailRetryTests.cs`

**Interfaces:**
- `GET /notifications` paged; `GET /notifications/unread-count`; `POST /notifications/{id}/read`; `POST /notifications/read-all`.
- `GET/PUT /notifications/preferences`; every category present; mandatory categories cannot be disabled (`400 mandatory_notification`).
- `ProcessEmailQueue` claims with `FOR UPDATE SKIP LOCKED`, retries with backoff, marks `Sent`/`Failed`, clears protected payload when terminal.
- `ExpireInvitations` marks pending expired invitations.
- Email provider is log-only by default; tests use a capturing provider.

- [ ] **Step 1: Write failing notification/email tests.**

Cover own-rows-only 404, unread count, mark read/all, preferences defaults, mandatory disable 400, idempotent notification dedupe, email retry schedule, two workers process once, payload cleared after terminal.

- [ ] **Step 2: Implement inbox/preferences and workers.**

- [ ] **Step 3: Verify and stage.**

Run:
```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --filter "FullyQualifiedName~Notification|FullyQualifiedName~Email"
git add -A
```

---

## Task 11: R2 integration gate

**Files:**
- Modify: `tests/Integration/Contracts/OpenApi/v1.json`
- Modify: `tests/E2E/api-types.generated.ts`
- Modify: `tests/E2E/tests/identity-todos.spec.ts` (add workspace journey)
- Test: `tests/Integration/Security/WorkspaceAuthorizationSweepTests.cs`
- Test: `tests/Integration/Security/CsrfTests.cs` (extend)
- Test: `tests/Integration/Security/LogLeakTests.cs` (extend)
- Test: `tests/Integration/Concurrency/WorkspaceConcurrencyTests.cs`

**Interfaces:**
- OpenAPI snapshot contains every R2 route and schema.
- Security sweep enumerates all R2 routes.
- E2E covers register → workspace → invite → accept → todo → assign → comment → notification.

- [ ] **Step 1: Regenerate OpenAPI snapshot.**

Run the existing contract test once to get the generated document, update `v1.json`, and re-run until the deep comparison passes.

- [ ] **Step 2: Extend security and concurrency suites.**

Cover cross-tenant 404, Guest visibility, CSRF on every mutating route, no secrets in logs, stale ETag, parallel accept, duplicate complete.

- [ ] **Step 3: Run the full R2 gate.**

Run:
```bash
dotnet test tests/Unit/Unit.csproj --no-restore --verbosity quiet
dotnet test tests/Architecture/Architecture.csproj --no-restore --verbosity quiet
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --verbosity quiet
dotnet build el.todo.slnx --no-restore --verbosity quiet
git add -A
```
Expected: all green. Do not commit.

---

# Phase R3 — Automation

## Task 12: Implement external authentication providers

**Files:**
- Create: `src/Api/Features/Identity/External/ExternalAuth.cs`
- Modify: `src/Api/Program.cs`
- Test: `tests/Integration/Features/Identity/ExternalAuthTests.cs`

**Interfaces:**
- Google/Microsoft challenge/callback; link/unlink.
- Providers are configuration-driven; disabled provider returns 404/400 consistently.
- Prevent unlinking the last usable authentication method (`409 last_auth_method`).
- Audit link/unlink events.

- [ ] **Step 1: Write failing external-auth tests with a fake provider.**
- [ ] **Step 2: Implement routes and provider registration.**
- [ ] **Step 3: Verify and stage.**

Run:
```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --filter "FullyQualifiedName~External"
git add -A
```

---

## Task 13: Implement recurrence domain and slices

**Files:**
- Create: `src/Api/Features/Scheduling/Recurrence/Recurrence.cs`
- Create: `src/Api/Infrastructure/Scheduling/RecurrenceScheduler.cs`
- Test: `tests/Integration/Features/Scheduling/RecurrenceTests.cs`
- Test: `tests/Unit/Scheduling/RecurrenceCalculatorGoldenTests.cs`

**Interfaces:**
- `POST/GET/PATCH /todos/{id}/recurrence`; `POST .../recurrence/stop`.
- One live rule per template; `409 recurrence_exists`.
- Validation: frequency, interval 1–365, weekly weekdays required, month day 1–31/-1, time zone valid, end date XOR max occurrences.
- Update recomputes `next_occurrence_utc` from now; generated todos untouched.
- Stop is idempotent (`Paused`/`Ended`).

- [ ] **Step 1: Write failing recurrence tests.**
- [ ] **Step 2: Implement slices and scheduler.**
- [ ] **Step 3: Verify and stage.**

Run:
```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --filter "FullyQualifiedName~Recurrence"
git add -A
```

---

## Task 14: Implement reminder slices

**Files:**
- Create: `src/Api/Features/Scheduling/Reminders/Reminders.cs`
- Modify: `src/Api/Features/Todos/UpdateTodo/UpdateTodo.cs`
- Modify: `src/Api/Features/Todos/CompleteTodo/CompleteTodo.cs`
- Modify: `src/Api/Features/Todos/DeleteTodo/DeleteTodo.cs`
- Modify: `src/Api/Features/Todos/RestoreTodo/RestoreTodo.cs`
- Test: `tests/Integration/Features/Scheduling/ReminderTests.cs`

**Interfaces:**
- `POST/GET /todos/{id}/reminders`; `PATCH/DELETE .../{rid}`.
- Absolute needs future time; BeforeDue needs due date and future computed time (`400 reminder_in_past`).
- Another recipient requires `TodoAssign` and active assignment.
- Max 10 per recipient; duplicate 409; update only while Scheduled; delete idempotent.
- Todo due/completion/delete/restore hooks keep reminders consistent.
- `IReminderScheduler.ReinstateForTodoAsync` must only reinstate reminders that were skipped for a reason that no longer applies (do not resurrect reminders skipped because the todo was completed).

- [ ] **Step 1: Write failing reminder tests.**
- [ ] **Step 2: Implement slices and hooks.**
- [ ] **Step 3: Verify and stage.**

Run:
```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --filter "FullyQualifiedName~Reminder"
git add -A
```

---

## Task 15: Implement scheduling workers

**Files:**
- Create: `src/Api/Features/Scheduling/Workers/GenerateRecurringTodos.cs`
- Create: `src/Api/Features/Scheduling/Workers/ProcessReminders.cs`
- Modify: `src/Api/Program.cs`
- Test: `tests/Integration/Workers/RecurrenceWorkerTests.cs`
- Test: `tests/Integration/Workers/ReminderWorkerTests.cs`

**Interfaces:**
- `GenerateRecurringTodos`: claim 50 rules with `FOR UPDATE SKIP LOCKED`; max 10 occurrences per cycle; older than 30 days recorded `Skipped`; unique `(rule, occurrence)`; no assignees/reminders copied.
- `ProcessReminders`: claim → finalize guarded `UPDATE ... WHERE status='Processing'`; zero rows sends nothing; one row notifies and saves.
- Two workers over the same batch process each row once.
- Lease expiry allows recovery; failures retry with backoff.

- [ ] **Step 1: Write failing worker tests with a deterministic `RunOnceAsync`.**
- [ ] **Step 2: Implement workers and claims.**
- [ ] **Step 3: Verify and stage.**

Run:
```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --filter "FullyQualifiedName~Worker"
git add -A
```

---

## Task 16: R3 integration gate

**Files:**
- Modify: `tests/Integration/Contracts/OpenApi/v1.json`
- Modify: `tests/E2E/api-types.generated.ts`
- Test: `tests/Integration/Security/CsrfTests.cs`
- Test: `tests/Integration/Security/AuthorizationSweepTests.cs`

- [ ] **Step 1: Regenerate OpenAPI and types.**
- [ ] **Step 2: Run full unit, architecture, integration and E2E gates.**
- [ ] **Step 3: Stage only.**

Run:
```bash
dotnet test tests/Unit/Unit.csproj --no-restore --verbosity quiet
dotnet test tests/Architecture/Architecture.csproj --no-restore --verbosity quiet
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --verbosity quiet
dotnet build el.todo.slnx --no-restore --verbosity quiet
git add -A
```

---

# Phase R4 — Reporting, Administration and Audit

## Task 17: Implement personal reporting

**Files:**
- Create: `src/Api/Features/Reporting/Dashboard/GetPersonalDashboard.cs`
- Create: `src/Api/Features/Reporting/Trends/GetProductivityTrends.cs`
- Test: `tests/Integration/Features/Reporting/PersonalReportingTests.cs`

**Interfaces:**
- `GET /dashboard?scope=personal|all`; `GET /dashboard/trends`.
- Counts: total, completed, pending, overdue, dueToday, completedThisWeek.
- `scope=all` adds assigned workspace todos in active memberships.
- Trends: from/to max 366 days, day/week buckets in caller time zone, zero-filled.
- Personal todos never counted in workspace totals.

- [ ] **Step 1: Write failing reporting tests with seeded data and time-zone boundaries.**
- [ ] **Step 2: Implement aggregate SQL.**
- [ ] **Step 3: Verify and stage.**

Run:
```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --filter "FullyQualifiedName~Reporting"
git add -A
```

---

## Task 18: Implement workspace reporting and CSV export

**Files:**
- Create: `src/Api/Features/Reporting/Dashboard/GetWorkspaceDashboard.cs`
- Create: `src/Api/Features/Reporting/MemberSummary/GetMemberSummary.cs`
- Create: `src/Api/Features/Reporting/Export/ExportTasksCsv.cs`
- Create: `src/Api/Common/Export/CsvWriter.cs`
- Test: `tests/Integration/Features/Reporting/WorkspaceReportingTests.cs`
- Test: `tests/Integration/Features/Reporting/CsvExportTests.cs`

**Interfaces:**
- `GET /workspaces/{id}/dashboard` (`ReportsView`); `GET /workspaces/{id}/reports/member-summary` (`ReportsMembers`).
- Member summary includes zero-count members.
- `GET /reports/todos.csv`: UTF-8 BOM, RFC 4180, streamed, 50,000-row limit → 413; cells starting `= + - @ \t \r` prefixed with `'`.
- Columns exactly as spec §7.8.

- [ ] **Step 1: Write failing workspace-report/export tests.**
- [ ] **Step 2: Implement queries and CSV writer.**
- [ ] **Step 3: Verify and stage.**

Run:
```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --filter "FullyQualifiedName~WorkspaceReporting|FullyQualifiedName~Csv"
git add -A
```

---

## Task 19: Implement administration and audit read

**Files:**
- Create: `src/Api/Features/Admin/Users/AdminUsers.cs`
- Create: `src/Api/Features/Admin/Roles/AdminRoles.cs`
- Create: `src/Api/Features/Admin/Audit/AuditRead.cs`
- Create: `src/Api/Features/Admin/Email/EmailDeliveryRead.cs`
- Create: `src/Api/Infrastructure/Security/GlobalRoleGuard.cs`
- Test: `tests/Integration/Features/Admin/AdminTests.cs`
- Test: `tests/Integration/Features/Admin/AuditReadTests.cs`

**Interfaces:**
- `GET /admin/users`; `GET /admin/users/{id}`; `POST /admin/users/{id}/disable`; `POST /admin/users/{id}/reactivate`; `POST /admin/users/{id}/roles`.
- PlatformAdministrator requires MFA for writes; SupportAdministrator read-only.
- Cannot modify self, last PlatformAdministrator, or disabled admin.
- `GET /admin/audit`; `GET /workspaces/{id}/audit-events`; `GET /admin/email-deliveries`.
- Every admin action writes a security audit row with before/after.

- [ ] **Step 1: Write failing admin/audit tests.**
- [ ] **Step 2: Implement guards and slices.**
- [ ] **Step 3: Verify and stage.**

Run:
```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --filter "FullyQualifiedName~Admin|FullyQualifiedName~Audit"
git add -A
```

---

## Task 20: Implement retention cleanup and account purge

**Files:**
- Create: `src/Api/Features/Platform/Workers/RunRetentionCleanup.cs`
- Modify: `src/Api/Program.cs`
- Test: `tests/Integration/Workers/RetentionCleanupTests.cs`

**Interfaces:**
- Purge todos soft-deleted > 30 days (children first), expired sessions > 30 days, completed account deletions after grace, audit rows past retention.
- Never purge before cutoff; bounded batch; idempotent.
- Audit/notification/email retention per config.

- [ ] **Step 1: Write failing retention tests with fixed `TimeProvider`.**
- [ ] **Step 2: Implement bounded cleanup.**
- [ ] **Step 3: Verify and stage.**

Run:
```bash
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --filter "FullyQualifiedName~Retention"
git add -A
```

---

## Task 21: R4 integration gate and final verification

**Files:**
- Modify: `tests/Integration/Contracts/OpenApi/v1.json`
- Modify: `tests/E2E/api-types.generated.ts`
- Modify: `tests/E2E/tests/identity-todos.spec.ts`
- Modify: `tests/Integration/Security/*.cs`
- Modify: `tests/Architecture/VerticalSliceArchitectureTests.cs` (only if allow-list changes are approved)

- [ ] **Step 1: Regenerate OpenAPI and E2E types.**
- [ ] **Step 2: Run the complete verification suite.**

Run:
```bash
dotnet restore el.todo.slnx
dotnet build el.todo.slnx --no-restore --verbosity quiet
dotnet test tests/Unit/Unit.csproj --no-restore --verbosity quiet
dotnet test tests/Architecture/Architecture.csproj --no-restore --verbosity quiet
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --verbosity quiet
```
Expected: all green. Record exact counts and any skips.

- [ ] **Step 3: Verify staging state.**

Run:
```bash
git status --short
git diff --cached --stat
```
Expected: all intended files staged; no commits.

- [ ] **Step 4: Final review.**

Dispatch a whole-branch reviewer subagent to check:
- spec compliance (Appendix D statuses);
- no hidden-resource 403 leaks;
- antiforgery on every mutating route;
- no wall-clock calls;
- one authorization path;
- no feature-to-feature slice references;
- no secrets in logs;
- migration/snapshot consistency;
- OpenAPI snapshot matches;
- tests cover every R2/R3/R4 row.

Do not commit. Do not push.

---

# Test Command Reference

```bash
# Unit
dotnet test tests/Unit/Unit.csproj --no-restore --verbosity quiet

# Architecture
dotnet test tests/Architecture/Architecture.csproj --no-restore --verbosity quiet

# Integration (Podman)
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock \
  dotnet test tests/Integration/Integration.csproj --no-restore --verbosity quiet

# Build
dotnet build el.todo.slnx --no-restore --verbosity quiet

# OpenAPI snapshot refresh (run the contract test, inspect diff)
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock \
  dotnet test tests/Integration/Integration.csproj --no-restore --filter OpenApiContract

# E2E (only after API is running through Aspire)
cd tests/E2E && npm test
```

# Requirement Coverage Map

| Plan task | Spec sections | Primary FR/US |
| --- | --- | --- |
| 1 | §5 | Schema for all modules |
| 2 | §4, §9 | Shared kernel, authorization, time |
| 3 | §2.5, §10.2 | FR-TODO-008/029/030/041; R1 retrofit |
| 4 | §10.1 | FR-IAM-006/007/024/030–031/040–047/054/070–075/080–084 |
| 5 | §10.3 | FR-WS-001–006/008 |
| 6 | §10.4 | FR-WS-020–030; US-MEM-001–010 |
| 7 | §10.5 | FR-COL-001–010 |
| 8 | §10.6 | FR-ORG-001–010 |
| 9 | §10.2 | FR-TODO-008/010/030; US-TODO-009/013–015 |
| 10 | §10.8, §11.3, §11.6 | FR-NOT-001–009 |
| 11 | §12, §13 | R2 gate |
| 12 | §10.1 | FR-IAM-017/050–053 |
| 13 | §10.7 | FR-SCH-001–006/010–012 |
| 14 | §10.7 | FR-SCH-007–009 |
| 15 | §11.4–11.5 | FR-SCH-002/010–012; FR-NOT-001 |
| 16 | §12, §13 | R3 gate |
| 17 | §10.9 | FR-REP-001–005 |
| 18 | §10.9 | FR-REP-006–008 |
| 19 | §10.10 | FR-IAM-090–095; FR-AUD-002/004/005; FR-NOT-009 |
| 20 | §11.7 | FR-AUD-006; FR-IAM-075 |
| 21 | §12–§14 | R4 gate |

# Execution Notes for Subagents

- Read the spec section for your task before writing tests.
- Read the existing R1 slice closest to your task; copy its structure, not its business rules.
- Do not create a new project or a new `DbContext`.
- Do not add a package unless the spec requires it; central package management is in `Directory.Packages.props`.
- Do not use `DateTimeOffset.UtcNow`; use the injected `TimeProvider`.
- Do not call `SaveChangesAsync` from a writer.
- Do not add `.AllowAnonymous()` unless the spec explicitly says the route is anonymous.
- Do not return a token from an invitation management response.
- Do not commit. Stage only.
- If a test cannot be made to fail first because the type does not exist, write the test and let compilation fail; that is the red state. Then add the minimal type.
- If the implementation reveals a spec ambiguity, stop and report it; do not silently invent a contract.

# Final Acceptance

The work is complete only when:

1. Every R2/R3/R4 row in spec Appendix D is implemented or explicitly `DEF`/`N/A`.
2. The full unit, architecture and integration suites pass.
3. The OpenAPI snapshot matches the implemented routes.
4. The security sweep covers every route.
5. The R1 regression suite passes after the retrofit.
6. All changes are staged, none committed.
