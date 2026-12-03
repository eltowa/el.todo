# Remaining Product Scope — Design Specification

| Property | Value |
| --- | --- |
| Document | Remaining Product Scope Design (everything beyond the R1 Identity + personal-todo baseline) |
| Date | 2026-12-02 |
| Status | Draft for implementation planning and Tech Lead review |
| Applies to | `src/Api` and `tests/` in this repository |
| Primary contract | `plans/04. TTD.v2 - Technical Design Document.md` (TTD-TODO-002) |
| Requirements | `plans/01. SRD — Business Requirements.md` (SRD-TODO-001), `plans/03. USAC - User Story & Acceptance Criteria.md` (USAC-TODO-001) |
| R1 baseline | `docs/superpowers/specs/2026-12-01-identity-personal-todos-design.md` and its plan |
| Audience | Backend engineers, QA, reviewers, and whoever writes the TDD plan for R2–R4 |

> **Reading rule.** This document is self-contained for the remaining product scope. Where it says "TTD §x" or "SRD §x", the reference is explanatory, not required reading. Where this document deliberately differs from TTD v2 or the SRD, the difference is recorded as an **Adaptation** or a **Conflict** and the reason is stated.

## 0.1 What this document covers

This specification covers **every requirement group that remains beyond the implemented R1 baseline**. It is not limited to the six modules selected by TTD v2. It includes:

1. the Identity remainder (resend confirmation, profile, email change, phone, MFA, recovery codes, external providers, passkeys, sessions/devices, account deletion, platform user administration);
2. the Todo remainder (workspace todos, archive/unarchive, subtasks, reorder, duplicate/bulk, saved views);
3. Workspaces, membership, invitations and ownership transfer;
4. Collaboration (assignments, comments/revisions/mentions, activity, watchers, assigned feed);
5. Organization (categories, tags, filtering);
6. Scheduling (recurrence, occurrence generation, reminders, time zones, DST);
7. Notifications (in-app, durable email queue, preferences, delivery status, digests/real-time);
8. Reporting (personal/workspace dashboards, trends, member summary, CSV, PDF);
9. Platform administration and audit (US-ADM, US-AUD, US-PLAT);
10. the non-functional requirements that change API design.

## 0.2 How to use this document

1. Read Sections 1–4 for intent, constraints, conflicts, chosen approach and module boundaries.
2. Build the database from Section 5 before writing slices, because almost every module shares tables.
3. Use Section 6 for the complete route inventory and Section 7 for payloads and validation.
4. Use Section 8 for authorization and hidden-resource behaviour; every slice must satisfy it.
5. Use Section 9 for ETag, idempotency and time rules.
6. Use Section 10 for per-slice algorithms and side effects.
7. Use Section 11 for workers, Section 12 for tests and the traceability matrix, Section 13 for migration/rollout, Section 14 for risks and decisions.
8. Use Appendix C for release phasing and Appendix D for the complete FR/US status matrix.

## 0.3 Normative language and classification

- **MUST** / **MUST NOT** are release-blocking.
- **SHOULD** is expected unless a documented reason exists.
- **MAY** is optional.
- `Code` values are stable API surface. Adding a code is allowed; renaming or removing one is breaking.

Every requirement in this document is classified with one of these statuses:

| Status | Meaning |
| --- | --- |
| **R1** | Already implemented in the delivered Identity + personal-todo baseline. No new work, but regression tests are mandatory. |
| **R2** | In scope for this implementation plan: collaboration foundation, identity remainder, todo remainder, workspace visibility retrofit, notification core, audit foundation. |
| **R3** | In scope for this implementation plan: external providers and scheduling automation (recurrence, reminders, time zones). Notification core ships in R2 because invitations and collaboration depend on it. |
| **R4** | In scope for this implementation plan: reporting, platform administration, audit read, CSV/data export, optional PDF if approved. |
| **DEF** | Explicitly deferred. The reason and the trigger for revisiting are stated in the traceability matrix or Section 14. |
| **N/A** | Not applicable to the API (for example a pure frontend requirement) or superseded by an approved TTD v2 decision. |

## 0.4 Two non-negotiable security rules

These apply to every route in this document and to every future route added to the same modules.

- **All state-changing authenticated routes require antiforgery.** Every `POST`, `PUT`, `PATCH` and `DELETE` that acts on an authenticated session MUST validate the `X-XSRF-TOKEN` header (or the configured antiforgery header) before doing any work. Missing or invalid token returns `400 antiforgery_invalid`. Explicitly anonymous routes (register, login, confirm email, resend confirmation, forgot/reset password, invitation preview, invitation accept/reject by token) are the only exceptions; they are rate-limited.
- **Hidden resources return 404.** If the caller is not allowed to know that a resource exists, the response is `404 not_found` (or the module-specific 404 code such as `invitation_not_found`). A `403 permission_denied` is used only when the caller can already see the resource but lacks the operation permission. The `AccessDecision` values `Allowed`, `Hidden`, `Denied` encode this consistently.

## 0.5 Source-of-truth and conflict policy

1. The SRD defines **what** the product must do and for whom.
2. The USAC defines **acceptance criteria** and the story catalogue.
3. TTD v2 defines **how** the current architecture implements a subset of the SRD.
4. This document is the reconciliation. It keeps every SRD requirement visible and maps it to a status.
5. When the SRD and TTD conflict, this document states the conflict in §2.4 and picks a resolution. A resolution is not silently embedded in code.
6. When the USAC has a story with no FR (or an FR with no story), the gap is recorded rather than dropped.

## 0.6 Document map

| Section | Content |
| --- | --- |
| 1 | Intent, goals, non-goals, anti-goals, success definition |
| 2 | Constraints, R1 compatibility, TTD-vs-SRD conflicts, scope boundaries |
| 3 | Approaches and chosen delivery strategy |
| 4 | Architecture, module boundaries, shared services, transaction contract |
| 5 | Full domain model and database schema |
| 6 | Complete API catalogue |
| 7 | Request/response schemas and validation limits |
| 8 | Authorization matrix and hidden-resource behaviour |
| 9 | Concurrency, idempotency, ETag and time handling |
| 10 | Per-slice behaviour and state transitions |
| 11 | Background jobs and workers |
| 12 | TDD test strategy and minimum test matrix |
| 13 | Migration, rollout and observability |
| 14 | Risks, open decisions and assumptions |
| A | Error code registry |
| B | Configuration keys and limits |
| C | Release phasing R2/R3/R4 |
| D | Complete FR/US traceability matrix |
| E | R1 retrofit checklist |

---

# 1. Intent, Goals and Non-Goals

## 1.1 Intent

R1 proved the architecture with Identity and personal Todos. This increment completes the product described by the SRD: a team todo platform with secure accounts, shared workspaces, collaboration, organization, time-based automation, notifications, reporting, platform administration and audit.

The deliverable of this document is not code. It is a build-ready contract from which a fresh engineer can write a TDD plan (failing tests first, then implementation) without re-reading the 70k-character SRD and the 110k-character TTD.

## 1.2 Why this document exists

TTD v2 is authoritative for architecture, but it covers only six feature modules and was written against a project named `Todo.Server` with names and patterns that differ from the actual repository. The SRD contains additional requirement groups (Identity remainder, Todo remainder, platform administration, audit, NFRs) that TTD v2 does not design. A literal copy of either document would either omit required scope or fail to compile against R1.

This specification:

- maps TTD names and decisions onto the current repository;
- preserves every SRD and USAC requirement in a traceability matrix;
- resolves TTD-vs-SRD conflicts explicitly;
- states every table, route, permission, side effect, worker rule and test obligation in one place;
- keeps R1 behaviour while extending it.

## 1.3 Goals

| ID | Goal | Success signal |
| --- | --- | --- |
| G-01 | Identity is complete enough for production self-service. | A user can confirm email, resend confirmation, update profile, change email, enable MFA with recovery codes, manage sessions, and delete their account under policy. |
| G-02 | Workspaces are fully usable. | A user can create a workspace, invite another user, have them accept, change roles, transfer ownership, leave, archive and delete. |
| G-03 | Workspace authorization is correct and uniform. | Role-matrix tests pass; a non-member gets 404 on every workspace resource; a Guest sees only assigned todos; a PlatformAdministrator who is not a member also gets 404. |
| G-04 | Todos are complete for personal and team use. | Workspace scope, archive/unarchive, subtasks, reorder, search, filters, pagination and bulk update work with deterministic paging and authorization. |
| G-05 | Collaboration is transactional and observable. | Assignment, comment, activity and notification rows appear in the same request that changed the todo. |
| G-06 | Organization data is scoped and safe. | Personal and workspace categories/tags never cross scopes; duplicate and limit errors are deterministic. |
| G-07 | Scheduling is correct across time zones and crash-safe. | Golden DST tests pass; duplicate workers never create duplicate occurrences or send the same reminder twice. |
| G-08 | Notifications are idempotent and respect preferences. | No duplicate notification for the same source key; mandatory categories cannot be disabled; emails retry durably. |
| G-09 | Reporting is accurate and fast enough. | Dashboard counts match seeded data; p95 budgets are met on the agreed dataset; CSV is safe and streamed. |
| G-10 | Administration and audit are safe. | Only authorized global roles can search, disable, reactivate and assign roles; every action is audited; the last administrator cannot be removed. |
| G-11 | R1 behaviour does not regress. | All R1 unit, integration, architecture, security and E2E tests remain green after the retrofit. |
| G-12 | The codebase remains one deployable API with vertical slices. | Architecture tests AT-01…AT-12 (plus §12.4 additions) pass. |

## 1.4 Non-goals

These are not delivered by this increment, even though some appear in the SRD as optional or later:

- Frontend Vue implementation, UI components, route guards, accessibility implementation. This document defines the API only. NFR-UX items are recorded where they constrain the API (for example error shapes and pagination).
- Attachments and object storage (SRD OQ-011, "future enhancement").
- Real-time collaboration via SignalR/WebSockets (FR-NOT-011 is `Could`; deferred).
- Daily/weekly email digests (FR-NOT-010 is `Could`; deferred).
- Reporting projections, materialised views, read replicas and a separate reporting store in the first release. TTD v2 §6.9 defines the escalation order; this document follows it.
- A general outbox/inbox or integration-event bus. See the conflict resolution in §2.4.
- A separate worker deployment image or a message broker. TTD v2 run roles are used.
- Billing, quotas beyond the explicit limits, analytics warehouses, and data export beyond CSV (and PDF in R4).
- Multi-tenancy beyond workspaces (OQ-001 default: personal accounts and multiple workspaces).
- Subtask attachments, subtask assignees, or nested subtasks.

## 1.5 Anti-goals

These are explicit anti-patterns. A review finding in this list blocks merge.

| Anti-goal | Why it is forbidden |
| --- | --- |
| A slice references another slice's types. | Violates vertical-slice isolation (AT-01) and makes features inseparable. |
| A handler writes rows directly instead of using the shared writer/service for that side effect. | Duplicates business rules and breaks the one-transaction contract. |
| A writer calls `SaveChangesAsync`. | Side effects would commit separately; the slice must save once. |
| `DateTime.Now`, `DateTime.UtcNow`, `DateTimeOffset.UtcNow`. | Tests become non-deterministic; AT-05 forbids it. |
| A global platform role bypasses workspace membership. | Leaks tenant data; BR-WS-005. |
| A missing membership returns 403 instead of 404. | Confirms existence of another tenant's data. |
| A list query does not start from `VisibleTo` or an explicit membership check. | One forgotten filter leaks data across users. |
| Enum values stored as integers or compared as magic strings in handlers. | Fragile, unsearchable, and violates the text-with-CHECK convention. |
| Business rules only in the validator or only in the frontend. | A second caller bypasses them. Put invariants in the entity and a DB CHECK. |
| A state transition writes a second activity or notification when the target state was already reached. | Duplicate history and duplicate emails. |
| Logging emails, tokens, comment bodies, passwords or protected payloads. | Secret leakage. |
| Adding an endpoint without an IDOR sweep and role-matrix entry. | The next route is the next leak. |
| Treating a `Could` requirement as implemented because the route exists. | The traceability matrix must say `DEF` and the API must not promise it. |
| Implementing an SRD requirement in a way that contradicts an approved TTD decision without recording the conflict. | Divergent architecture and silent scope loss. |

## 1.6 Definition of success for this increment

A demo script can, against a clean database:

1. Register and confirm three users (Owner, Admin/Member, Guest). Resend a confirmation, change a profile, change an email, enable MFA, generate recovery codes, list sessions, revoke one session.
2. Create a workspace, invite all three, accept invitations, change a role, transfer ownership.
3. Create a workspace todo, assign it to the Guest, comment with a mention, watch it, complete it, and see activity plus notifications.
4. Create personal and workspace categories/tags, tag a todo, filter by tag, archive and unarchive a todo, create and reorder subtasks.
5. Create a weekly recurring todo in `Asia/Ho_Chi_Minh`, run the recurrence worker, and see the generated occurrence exactly once.
6. Create a `BeforeDue` reminder, run the reminder worker, and see one in-app notification and one queued email.
7. Open the personal dashboard, trends, workspace dashboard and member summary, and download a CSV with safe escaping.
8. As a PlatformAdministrator with MFA, search users, disable and reactivate one, assign a global role, and read the audit history.
9. As a non-member or with the wrong global role, receive 404 or 403 consistently with §8.

# 2. Constraints, R1 Compatibility and Scope Boundaries

## 2.1 Hard technical constraints

| Area | Constraint |
| --- | --- |
| Runtime | .NET 11, ASP.NET Core Minimal APIs, C# nullable enabled, warnings as errors. |
| Persistence | PostgreSQL 17; one database, one schema `app`, one `AppDbContext`; foreign keys enforced. |
| Identity | ASP.NET Core Identity with cookie authentication; `__Host-todo.auth`; `sid` claim session validation. |
| IDs | `Guid.CreateVersion7()` generated in code. Clients never send primary keys. |
| Time | `TimeProvider` injected everywhere. UTC `DateTimeOffset` for instants. Local time only for recurrence, stored as `timestamp without time zone` plus IANA `time_zone_id`. |
| Time zones | IANA IDs validated with NodaTime TZDB. `TimeZoneInfo` MUST NOT be used for recurrence. |
| Enums | Stored as `text` with a `CHECK`; JSON uses PascalCase strings; never integers. |
| Soft delete | Nullable `deleted_at`; EF global query filter where applicable. `IgnoreQueryFilters()` only in allow-listed slices (§5.11). |
| Naming | EF Core snake_case convention; logical names map to physical snake_case. |
| Errors | RFC 9457 `application/problem+json`; stable `code`; safe `detail`; `correlationId` equals trace ID and `X-Correlation-Id`. |
| API prefix | `/api/v1`. |
| Pagination | `page` ≥ 1; `pageSize` default 25, max 100; above 100 is `400`, not clamped; every sort ends with `id`. |
| Concurrency | `Version` maps to PostgreSQL `xmin`, exposed as `ETag: W/"<xmin>"`. |
| Transactions | One `SaveChangesAsync` per successful mutating handler. Set-based SQL is wrapped in `InTransactionAsync`. |
| Security | All state-changing authenticated routes require antiforgery. Hidden resources return 404. |
| Secrets | No passwords, tokens, protected payloads, comment bodies or email bodies in logs or audit `data`. |
| Encoding | JSON is camelCase; timestamps are ISO 8601 UTC with `Z`; nullable fields are present as `null`. |
| Rate limits | Authentication, invitation, resend, export and admin search endpoints are rate-limited with `429` and `Retry-After`. |

## 2.2 Repository reality versus TTD v2 names

The implementation MUST use the repository names below. The TTD's `Todo.Server` names are conceptual only.

| TTD v2 | Repository reality | Decision |
| --- | --- | --- |
| `src/Todo.Server` | `src/Api` | Keep `src/Api`. |
| Namespace `Todo.Server.*` | Namespace `Api.*` | Keep `Api.*`. |
| `AppDbContext` in `Todo.Server.Infrastructure` | `Api.Infrastructure.Persistence.AppDbContext` | Keep. |
| `ICurrentUser.UserId` is `Guid` | `Guid? UserId` | Keep nullable; new code uses `if (currentUser.UserId is not Guid userId) return Unauthenticated();`. |
| `ITodoAccess.GetAsync/Evaluate/VisibleTo` | Only `GetAccess(Guid ownerUserId, Guid? currentUserId)` exists | Expand in place; remove the old method only after every R1 slice is migrated. |
| `AddSlices()` assembly scan for handlers | Handlers are registered manually in `Program.cs` | Add per-module `Add<Module>Slices()` extension methods; register handlers explicitly. Endpoints remain assembly-scanned by `IEndpoint`. |
| `ValidationFilter<T>` | Non-generic `ValidationFilter` resolves `IValidator<T>` from arguments | Keep the non-generic filter; do not churn R1. |
| `ErrorKind.RateLimited` | `ErrorKind.TooManyRequests` | Map `TooManyRequests` to HTTP 429 and code `rate_limited`. |
| `WorkspacePermission` enum in `Services/` | New | Add `Api.Services.Workspaces.WorkspacePermission`. |
| `IActivityWriter`, `IAuditWriter`, `INotificationWriter`, `IEmailQueue`, `IReminderScheduler`, `RecurrenceCalculator` | New | Add under `Api.Services.*` and `Api.Infrastructure.*` as specified in §4. |
| `Todo.Server.Tests` | `tests/Unit`, `tests/Integration`, `tests/Architecture`, `tests/E2E` | Keep existing layout; mirror module folders. |
| `Hosting:Role` run roles | Not present in R1 `Program.cs` | Add in R2; default `all`; worker-only role registers background services. |
| `security_audit_events` | Not present in the R1 migration | Add in R2 as the first schema migration of this increment. |

### 2.2.1 Current R1 entity and slice facts the new code must respect

- `TodoItem` already has `Id`, `OwnerUserId`, `WorkspaceId`, `CategoryId`, `Title`, `Description`, `Priority`, `Status`, `DueAt`, `CompletedAt`, `CompletedByUserId`, `ArchivedAt`, `DeletedAt`, `DeletedByUserId`, `CreatedAt`, `UpdatedAt`, `Version`.
- `TodoItem.Create(...)` does not accept workspace or category. It MUST be extended (overload or additional parameters) without changing existing call sites' semantics.
- `TodoItem.Complete/Reopen/Archive/SoftDelete/Restore` return `bool` where `true` means state changed. Keep that contract and add side effects only on `true`.
- `AppDbContext` extends `IdentityDbContext<TodoIdentityUser, IdentityRole<Guid>, Guid>`, uses `app` schema, and has only `TodoItems` and `UserSessions` DbSets.
- `TodoItemConfiguration` maps `Version` to `xmin` and applies the soft-delete query filter.
- `ICurrentUser` has only `UserId` and `IsAuthenticated`.
- `ITodoAccess` is personal-owner-only.
- R1 slices validate antiforgery manually with `IAntiforgery.ValidateRequestAsync` and map `AntiforgeryValidationException` to `400 antiforgery_invalid`.
- R1 `GET /todos` already supports `q`, single-value `status`, single-value `priority`, `dueFrom`/`dueTo`, `page`, `pageSize`, `sort` and `direction`.
- R1 tests use `PostgresApiFixture` (Testcontainers + Respawn), `TodoTestBase`, `MutableTimeProvider`, `CapturingIdentityEmailSender`, and an OpenAPI snapshot at `tests/Integration/Contracts/OpenApi/v1.json`.
- Existing Identity tables are `asp_net_*`; `user_sessions` has `id`, `user_id`, `created_at`, `last_seen_at`, `expires_at`, `revoked_at`, `revoked_reason`, `ip_address`, `user_agent`, `is_persistent`.

## 2.3 Compatibility decisions

| ID | Decision | Compatibility impact |
| --- | --- | --- |
| C-01 | Keep `src/Api` and `Api.*`. | None. |
| C-02 | Extend `ICurrentUser` additively with `SessionId`, `GlobalRoles`, `HasMfa`, `TimeZoneId`, `Locale`, `Email`. Keep `UserId` nullable. | Existing slices compile unchanged. New reporting/notification/admin code uses the new members. |
| C-03 | Replace `ITodoAccess` with the expanded interface in §4.3. Keep `GetAccess` temporarily, marked `[Obsolete]`, until all R1 slices are migrated; remove it in the same release. | R1 slice behaviour unchanged until the retrofit PR. |
| C-04 | Keep the non-generic `ValidationFilter`. | No change to R1 endpoints. |
| C-05 | Add a shared `AntiforgeryFilter` in `Common/Http`. New state-changing slices use it. R1 slices may keep manual validation until the retrofit; the security test treats both as valid. | No security regression; less boilerplate for new slices. |
| C-06 | Add `InTransactionAsync` and `ToPagedAsync` helpers to `Common`. | New code uses them; R1 read slices remain valid. |
| C-07 | Add NodaTime and register `DateTimeZoneProviders.Tzdb` behind an `IClockZoneResolver` service. | New scheduling code only. |
| C-08 | Add `Hosting:Role` (`api`, `worker`, `all`), default `all`. | Local development unchanged; production can split. |
| C-09 | Keep enum JSON as PascalCase strings via the global `JsonStringEnumConverter`. | Consistent with R1. |
| C-10 | Add Identity extension columns to `asp_net_users` with defaults so existing rows are valid. | Expand migration; R1 login keeps working. |
| C-11 | Add `security_audit_events` without changing existing R1 endpoints' responses. | R1 behaviour unchanged; audit is written by new and retrofitted slices. |
| C-12 | Add `subtasks` as a Todos-module table even though TTD v2 defines it; the SRD requires it (FR-TODO-030) and USAC has stories. | New table; no R1 impact. |
| C-13 | Keep the existing `CapturingIdentityEmailSender` contract for R1 flows and introduce `IEmailQueue` for outbound queued email. | R1 email tests keep passing; new flows use the queue. |
| C-14 | Distinguish "global roles" from "workspace roles" in claims and in `RolePermissions`. | Prevents the BR-WS-005 confusion. |

## 2.4 TTD v2 vs SRD conflicts and resolutions

The SRD is not fully consistent with TTD v2. These conflicts are real and MUST NOT be resolved by silently dropping requirements.

| ID | Conflict | SRD says | TTD v2 says | Resolution in this specification |
| --- | --- | --- | --- | --- |
| X-01 | Outbox / integration events | SRD §8.3 MOD-ARCH-005, §12.1 "durable message queue or outbox", US-PLAT-004 requires outbox processing. | TD-V2-04 removes outbox/inbox; side effects in the slice transaction. | **TTD wins for the first release.** `email_deliveries` is the only durable queue; all business side effects are written in the same transaction through shared writers. US-PLAT-004 is marked **N/A (superseded)** in the traceability matrix. Reintroduce an outbox only if a measured failure mode requires it (Appendix C, trigger: cross-process side effect that cannot be made atomic). |
| X-02 | Module projects and per-module `DbContext` | SRD §8.3 MOD-ARCH-002/004 and US-PLAT-002 require each module to own its DbContext. | TD-V2-01/02: one project, one schema, one DbContext. | **TTD wins for delivery.** One `AppDbContext`; module ownership is enforced by folder conventions, `DbContext` extension methods per module, and architecture tests that forbid one module's slices from using another module's tables directly (except the documented read-only reporting and workspace-cascade exceptions). US-PLAT-002 is satisfied in spirit, not by separate contexts. |
| X-03 | Reporting projection | SRD §7.8 lists `ReportingProjection` and `DailyTaskStatistics`; SRD §13.2 NFR-PER-003/004 imply pre-aggregation. | TD-V2-05: reports query operational tables directly; escalate to covering index → materialised view → read replica. | **TTD wins initially.** No projection table in R4. NFR-PER-003 is met by aggregate SQL that reads only counts. The escalation trigger and owner are in §10.11 and §14. |
| X-04 | Separate worker deployment | SRD §8.1 and §17.3 list a background worker as a production component. | TD-V2-01: one image with run roles `api`, `worker`, `all`. | **Compatible resolution:** one image, `Hosting:Role=worker` in production; a separate deployment is a configuration choice, not a code change. |
| X-05 | Passkeys | FR-IAM-018/060–064 are `S`/`P2`. | TD-V2-12 assumes first-party passkey support and says confirm in a spike; may defer or use third-party WebAuthn. | **Deferred to R4/DEF.** Passkeys are not required for R2/R3. The API does not expose passkey routes until the spike confirms the library and .NET support. See §14 OD-08. |
| X-06 | External providers | FR-IAM-017/050–053 are `S`/`P1`–`P2`. | TTD v2 only sketches `ExternalLogin` routes. | **In scope R3.** Google and Microsoft providers are configuration-driven; the route contract is stable even if a provider is disabled. |
| X-07 | Bulk update / duplicate / saved views | FR-TODO-009 (`C`), FR-TODO-010 (`S`), FR-TODO-048 (`C`). | TTD v2 does not design them. | **Duplicate and saved views deferred.** Bulk update is in R2 as `POST /todos/bulk` because the underlying authorization and soft-delete rules already exist; if the product owner rejects it, it is a one-route removal with no schema impact. |
| X-08 | Workspace audit read API | SRD FR-AUD-004 is `S`; US-AUD-002 is `P2`. | TTD v2 writes workspace audit but has no read route. | **In scope R4** at `GET /workspaces/{id}/audit-events` for Owner/Admin, plus the platform audit route. The table is written from R2 so no data is lost while the read API waits. |
| X-09 | Digests and real-time | FR-NOT-010/011 are `C`. | TTD v2 does not design them. | **Deferred (DEF).** The schema and notification writer are shaped so a digest job or SignalR hub can be added without changing existing rows. |
| X-10 | Phone verification | FR-IAM-032–034 are `S`. | TTD v2 lists phone routes as "Should" but no provider design. | **Deferred to R4/DEF** unless an SMS provider is approved. The API contract is specified so the implementation is additive. |
| X-11 | `.NET 10 LTS` | SRD does not pin a version. | TD-V2-12 says .NET 10. | **Adaptation:** the repository is already .NET 11. Keep .NET 11; this is a factual supersession, not a scope change. |

## 2.5 R1 retrofit obligations

The following R1 slices MUST change in the release that introduces the relevant tables. They are not new modules, but the new modules are incorrect without them.

| R1 slice / area | Retrofit | Release |
| --- | --- | --- |
| `CreateTodo` | Accept `workspaceId` and `categoryId`; authorize workspace membership and `TodoCreate`; reject archived workspace; create with workspace/category; write `TodoCreated` activity. | R2 |
| `GetTodos` | Start from `VisibleTo`; add `scope`, `workspaceId`, `state`, multi-value `status`/`priority`, `overdue`, `categoryId`, `tagId[]`, `tagMode`, `assignedToMe`; deterministic paging. | R2 |
| `GetTodo` | Use `ITodoAccess.GetAsync`; return 404 for hidden; keep ETag. | R2 |
| `UpdateTodo` | Use `TodoAccess.Edit`; reject archived todo/workspace; validate category scope; on due-date change call `IReminderScheduler.OnTodoDueChangedAsync`; write `TodoUpdated` activity with changed fields. | R2/R3 |
| `CompleteTodo` | Use `TodoAccess.Edit`; write `TodoCompleted` activity; skip reminders; handle `AfterCompletion` recurrence; notify watchers except the actor. | R2/R3 |
| `ReopenTodo` | Use `TodoAccess.Edit`; write `TodoReopened` activity; reinstate reminders. | R2/R3 |
| `DeleteTodo` | Use `TodoAccess.Delete`; write `TodoDeleted` activity; skip reminders; allow workspace Owner/Admin within retention. | R2/R3 |
| `RestoreTodo` | Use `TodoAccess.Delete`; allow deleter, workspace Owner/Admin within 30 days; write `TodoRestored`; reinstate reminders. | R2/R3 |
| `ChangePassword`, `ResetPassword` | Invalidate other sessions and write `PasswordChanged` / `PasswordResetCompleted` audit events. | R2 |
| `Login`, `Logout` | Write `LoginSucceeded`, `LoginFailed`, `AccountLockedOut`, `SessionRevoked` audit events; keep generic error bodies and latency. | R2 |
| `RegisterUser`, `ConfirmEmail`, `ResendEmailConfirmation` | Write `AccountRegistered`, `EmailConfirmed` audit events; route confirmation email through `IEmailQueue` if the queue exists, otherwise keep the R1 sender. | R2 |
| Every R1 state-changing endpoint | Ensure antiforgery is validated; the security sweep treats manual and filter-based validation equally. | R1/R2 |

**Non-negotiable:** after the retrofit, there MUST be exactly one authorization path for todos (`ITodoAccess`). No handler may keep a personal-owner-only check.

## 2.6 Explicit scope boundaries

### In scope

- All requirement groups listed in §0.1.
- Shared services and writers those modules need.
- Schema migrations for all new tables, columns, indexes and constraints in §5.
- Background workers in §11.
- R1 retrofit for workspace-aware todo visibility, session invalidation and audit.
- Security, concurrency, time-zone, migration and observability obligations.

### Out of scope, owned elsewhere

| Area | Owner | Why not here |
| --- | --- | --- |
| Frontend Vue implementation | Frontend plan | API only. |
| Attachments and object storage | Future | SRD OQ-011. |
| SignalR / real-time | Future | FR-NOT-011 is `Could`. |
| Digests | Future | FR-NOT-010 is `Could`. |
| Passkeys | Future (R4/DEF) | TD-V2-12 spike not done. |
| Phone/SMS | Future (R4/DEF) | No SMS provider approved. |
| Reporting projections and read replicas | Future | TTD v2 §6.9 escalation only after measured need. |
| General outbox / message broker | Not approved | X-01. |
| Billing and analytics warehouse | Not in SRD | Product boundary. |

### Boundary rules

1. A module may use another module's **shared service** or **domain entity**, never another module's slice types.
2. Reporting may query other modules' tables through `AppDbContext` because TTD v2 allows direct SQL on operational tables; it MUST start from `VisibleTo` or an explicit membership check.
3. Notifications is a shared service used by all modules; it may read `todo_items`, `workspaces` and `asp_net_users` for composition but MUST NOT mutate them.
4. Scheduling may mutate `todo_items` (generated occurrences) and `reminders`; it MUST NOT mutate workspace membership or comments.
5. Workspaces may cascade to assignments, watchers, reminders, recurrence rules, categories, tags and invitations inside its delete transaction; this is the one allowed cross-table cascade, and it is set-based SQL in `InTransactionAsync`.
6. Admin slices may mutate `asp_net_users` and `user_sessions`; they MUST NOT mutate workspace data directly, except to resolve ownership/deletion preconditions through shared services.

## 2.7 Configuration and limits

| Key | Default | Used by |
| --- | --- | --- |
| `Limits:OwnedWorkspaces` | 20 | CreateWorkspace |
| `Limits:AssigneesPerTodo` | 10 | AssignTodo |
| `Limits:TagsPerTodo` | 20 | AssignTag |
| `Limits:RemindersPerTodoPerRecipient` | 10 | CreateReminder |
| `Limits:CategoriesPerScope` | 100 | CreateCategory |
| `Limits:TagsPerScope` | 200 | CreateTag |
| `Limits:SubtasksPerTodo` | 100 | CreateSubtask |
| `Limits:MentionsPerComment` | 20 | AddComment |
| `Limits:ExportRows` | 50000 | ExportTasks |
| `Limits:MaxTrendDays` | 366 | GetProductivityTrends |
| `Limits:InvitationsPerWorkspacePerHour` | 20 | InviteMember, ResendInvitation |
| `Limits:BulkTodos` | 100 | BulkUpdateTodos |
| `Invitations:ExpiryDays` | 7 | InviteMember |
| `Identity:RequireConfirmedEmail` | true | Login |
| `Identity:LockoutFailures` | 5 | Login |
| `Identity:LockoutMinutes` | 15 | Login |
| `Identity:PasswordMinLength` | 12 | Register/ChangePassword/ResetPassword |
| `Identity:SessionAbsoluteDays` | 30 | Session issuance |
| `Identity:SessionIdleMinutes` | 120 | Session validation |
| `Identity:DeletionGraceDays` | 30 | DeleteAccount, retention |
| `Workers:EmailPollSeconds` | 5 | ProcessEmailQueue |
| `Workers:ReminderPollSeconds` | 30 | ProcessReminders |
| `Workers:RecurrencePollSeconds` | 60 | GenerateRecurringTodos |
| `Workers:LeaseMinutes` | 2 | All claim-based workers |
| `Workers:RecurrenceBatch` | 50 | GenerateRecurringTodos |
| `Workers:MaxOccurrencesPerRulePerCycle` | 10 | GenerateRecurringTodos |
| `Workers:RecurrenceSkipOlderThanDays` | 30 | GenerateRecurringTodos |
| `Retention:DeletedTodoDays` | 30 | Delete/Restore, cleanup |
| `Retention:AccountDeletionGraceDays` | 30 | cleanup |
| `Retention:AuditDays` | 365 | cleanup |
| `Retention:EmailDeliveryDays` | 90 (proposed) | cleanup |
| `Retention:NotificationDays` | 365 (proposed) | cleanup |
| `Hosting:Role` | `all` | Program composition |

`appsettings.Development.json` may lower batch sizes; tests override via `ConfigureAppConfiguration`. Secrets never appear in configuration files committed to the repository.

# 3. Approaches Considered

## 3.1 Approach A — Big-bang port of TTD v2 plus SRD gaps

Translate the TTD's `Todo.Server` layout and all module slices into `src/Api` in one delivery, and fill the SRD gaps (identity remainder, subtasks, admin, audit) at the same time.

**Advantages**

- One coherent design; no temporary dual interfaces.
- All cross-module tests can be written once.
- Fastest path if the team is large and the design is flawless.

**Disadvantages**

- The TTD has naming and schema gaps (nullable `UserId`, missing ETags on several mutable resources, ambiguous recurrence template semantics, no read API for workspace audit) and the SRD has conflicts with TTD (outbox, per-module DbContext, reporting projection). A big-bang port freezes those gaps into code.
- R1 slices would be rewritten before any workspace value is delivered.
- The review surface is enormous; a wrong shared-service signature blocks every module.
- Rollback is all-or-nothing; a defect in email delivery can block workspace launch.

**Verdict:** rejected. Suitable only for a greenfield project, not an increment on a working R1.

## 3.2 Approach B — Fully modular monolith with per-module persistence and outbox

Return to the v1 architecture: one project per module, module-specific `DbContext`s, integration events, an outbox dispatcher per module and idempotent consumers for notifications, email, activity and reporting projections.

**Advantages**

- Strong compile-time module boundaries.
- Side effects survive process crashes better in theory.
- A module can be scaled or deployed independently later.

**Disadvantages**

- Directly contradicts the approved TTD v2 (`TD-V2-01`, `TD-V2-02`, `TD-V2-04`) and the R1 design.
- Cross-module operations (delete workspace → todos/reminders/rules/categories/invitations) become distributed transactions or sagas.
- More infrastructure and more failure modes for a product that does not yet need them.
- The team would maintain an event schema and consumers before validating the features.

**Verdict:** rejected for this increment. Revisit only if a measured cross-process side effect cannot be made atomic; the trigger is recorded in §2.4 X-01 and Appendix C.

## 3.3 Approach C — Staged, expand-compatible vertical slices with a shared kernel (chosen)

Deliver the remaining scope in release-sized stages, each adding tables and slices without breaking the previous release. Keep one project, one schema, one `AppDbContext`. Extend shared services in place. Use writers for same-transaction side effects and small workers only for time-driven work.

**Advantages**

- R1 stays green and production-usable at every stage.
- Each stage is independently reviewable and testable.
- Shared-service signatures are proven by the first module that uses them before the next module depends on them.
- Migrations are additive/expand-contract, so rollback is a code rollback, not a data restore.
- Every SRD group has a home and a release, so nothing is dropped by accident.
- Matches TTD v2's actual architectural decisions and the repository's R1 conventions.

**Disadvantages**

- Temporary dual interfaces (`GetAccess` plus `GetAsync`) during the R2 retrofit.
- Requires discipline: a slice added without using the shared service can silently create a second path.
- Reporting indexes and worker tuning may need a follow-up release.
- Some SRD requirements are deferred; the product owner must accept that explicitly.

**Mitigations**

- The R1 retrofit checklist in Appendix E is a release gate.
- Architecture tests forbid slice-to-slice references and missing authorization.
- The security sweep enumerates every route from OpenAPI, so a new slice cannot hide.
- Each stage has a migration plan and a test matrix in §12.
- The traceability matrix in Appendix D makes deferral visible.

**Verdict:** chosen.

## 3.4 Approach D — Read-model/projection service for reporting (deferred)

Build `todo_facts` or a separate reporting store, fed by workers, and serve dashboards from it.

**Advantages:** predictable dashboard latency; isolates reporting load.

**Disadvantages:** adds a second source of truth, eventual consistency, backfill and reconciliation. TTD v2 `TD-V2-05` explicitly rejects projections until measured queries miss budget.

**Verdict:** deferred. §10.11 defines query budgets and the escalation order: covering index → materialised view → read replica.

## 3.5 Approach E — Identity-first completion then collaboration

Complete the Identity remainder (MFA, sessions, email change, account deletion, admin) before touching workspaces.

**Advantages:** a security-complete account system before multi-tenant data exists; simpler authorization while there are no workspace roles.

**Disadvantages:** delays the team value that the product is built around; account deletion cannot be finalized before workspace ownership transfer exists; admin audit is more useful once workspace events exist.

**Verdict:** partially adopted. Identity security prerequisites (session invalidation, audit table, MFA primitives, profile/time zone) are delivered at the start of R2, but the full identity remainder runs in parallel with workspaces because account deletion and admin depend on the workspace model. See Appendix C.

## 3.6 Decision summary

| Criterion | A Big-bang | B Modular + outbox | C Staged slices | D Projection | E Identity-first |
| --- | --- | --- | --- | --- | --- |
| Fits approved TTD v2 | Partial | No | Yes | Yes (later) | Yes |
| Covers full SRD without loss | Medium | High | High (with explicit DEF) | High | Medium |
| R1 stability during delivery | Low | Low | High | High | High |
| Cross-module transaction correctness | Medium | Low | High | High | High |
| Delivery speed for remaining scope | Low | Low | High | Medium | Low |
| Operational complexity | Medium | High | Low | High | Medium |
| Reversibility | Low | Low | High | Medium | High |
| Chosen | No | No | **Yes** | Later | Partial |

**Chosen approach C, with a strict stage order:**

1. **Schema expand (R2):** Identity extension columns, `security_audit_events`, Workspaces, Organization, Collaboration, Todo subtasks/archive/occurrence columns; shared kernel; R1 workspace-visibility and audit retrofit.
2. **R2 delivery:** Identity remainder (profile, email change, MFA, recovery codes, sessions, resend confirmation); workspace, member and invitation slices; collaboration and organization slices; todo workspace scope, archive, subtasks, bulk update; hook activity, audit and notifications.
3. **R3 delivery:** external providers; scheduling (recurrence, reminders, workers). Notification core (writer, inbox, preferences, email queue/worker) ships in R2 because invitations and collaboration create notifications.
4. **R4 delivery:** reporting (dashboards, trends, member summary, CSV; PDF only if OD-06 is approved); platform administration (search, disable, reactivate, global roles); audit read APIs; account deletion completion; passkeys/phone only if OD-08/OD-09 are approved; hardening.
5. **R5 (hardening, outside this document's implementation plan):** observability, load tests, backup/restore drill, security review.

# 4. Architecture and Module Boundaries

## 4.1 Runtime composition

One process image, one `Program.cs`, three run roles. The role is read from `Hosting:Role` (`api`, `worker`, `all`; default `all`).

```text
                         ┌──────────────────────────────────────────┐
                         │            src/Api (one app)             │
                         │                                          │
  HTTPS /api/v1  ──────► │  Common ── Domain ── Services ── Identity │
                         │     │          │          │         │    │
                         │  Infrastructure/Persistence/AppDbContext  │
                         │     │                                    │
                         │  Features/** (vertical slices)            │
                         │     │                                    │
                         │  Background slices (worker role)          │
                         └──────────────────────────────────────────┘
                                      │
                              PostgreSQL (app schema)
```

- API role: pipes, authentication, authorization, antiforgery, endpoint mapping.
- Worker role: hosted services only; no HTTP endpoints mapped.
- All role: both, for local development and small deployments.

`Program.cs` composition is extended, not replaced:

```csharp
var role = builder.Configuration["Hosting:Role"] ?? "all";

builder.Services
    .AddCommon(builder.Configuration)              // TimeProvider, ICurrentUser, problem details, paging, antiforgery filter
    .AddPersistence(builder.Configuration)         // AppDbContext
    .AddIdentityAndSecurity(builder.Configuration) // Identity, cookies, sessions, token provider, rate limits
    .AddSharedServices()                           // §4.3
    .AddIdentitySlices()
    .AddTodoSlices()
    .AddWorkspaceSlices()
    .AddCollaborationSlices()
    .AddOrganizationSlices()
    .AddSchedulingSlices()
    .AddNotificationSlices()
    .AddReportingSlices()
    .AddAdminSlices();

if (role is "worker" or "all")
{
    builder.Services.AddBackgroundSlices();
}

var app = builder.Build();
if (role is "api" or "all")
{
    app.UseCommonPipeline();
    app.MapEndpoints();
}
app.MapHealthChecks("/health/live");
app.MapHealthChecks("/health/ready");
app.Run();
```

Migrations are applied by an explicit command or AppHost migrator, never during normal API startup (except the existing isolated E2E environment).

## 4.2 Folder layout

The layout follows the R1 convention and the empty Workspaces directories already created in the repository.

```text
src/Api/
├── Program.cs
├── Common/
│   ├── Http/            IEndpoint, EndpointExtensions, ProblemDetailsExtensions,
│   │                    CorrelationIdMiddleware, AntiforgeryFilter, RateLimitPolicies
│   ├── Results/         ErrorOr<T>, Error, ErrorKind
│   ├── Validation/      ValidationFilter
│   ├── Paging/          PageRequest, PagedResponse<T>, ToPagedAsync
│   └── Time/            IClockZoneResolver, NodaTimeClockZoneResolver
├── Domain/
│   ├── Todos/           TodoItem, Subtask, TodoStatus, TodoPriority
│   ├── Identity/        (extension constants and enums only; Identity entities stay in Infrastructure/Identity)
│   ├── Workspaces/      Workspace, WorkspaceMember, WorkspaceInvitation,
│   │                    WorkspaceAuditEvent, WorkspaceRole, WorkspaceStatus,
│   │                    MemberStatus, InvitationStatus
│   ├── Collaboration/   TodoAssignee, TodoComment, TodoCommentRevision,
│   │                    TodoWatcher, TodoActivity, ActivityType
│   ├── Organization/    Category, Tag, TodoTag, OrganizationScope
│   ├── Scheduling/      RecurrenceRule, ScheduledOccurrence, Reminder,
│   │                    RecurrenceFrequency, GenerationPolicy, ReminderKind,
│   │                    ReminderStatus
│   └── Notifications/   Notification, NotificationPreference, EmailDelivery,
│                        NotificationCategory, EmailDeliveryStatus
├── Infrastructure/
│   ├── Persistence/     AppDbContext, Configurations/, Migrations/, ModuleDbSets
│   ├── Identity/        TodoIdentityUser, UserSession, SecurityAuditEvent,
│   │                    IdentityEmailSender, IdentityTokenProtector
│   ├── Security/        CurrentUser, TodoAccess, WorkspaceAccess, RolePermissions,
│   │                    GlobalRoleGuard, SessionValidator, AdminGuard
│   ├── Workspaces/      InvitationTokenService, WorkspaceAuditWriter
│   ├── Notifications/   NotificationWriter, EmailQueue, TokenProtector,
│   │                    ScribanTemplateRenderer
│   └── Scheduling/      ReminderScheduler, RecurrenceCalculator
├── Services/
│   ├── Workspaces/      IWorkspaceAccess, WorkspacePermission, Membership
│   ├── ITodoAccess.cs   expanded todo access contract
│   ├── Collaboration/   IActivityWriter
│   ├── Notifications/   INotificationWriter, NotificationDraft, IEmailQueue
│   ├── Scheduling/      IReminderScheduler, IRecurrenceCalculator
│   ├── Identity/        IAccountService, ISessionService, IEmailChangeService
│   └── IAuditWriter.cs
└── Features/
    ├── Identity/
    │   ├── Registration/      Register, ConfirmEmail, ResendConfirmation
    │   ├── Authentication/    Login, LoginMfa, LoginRecoveryCode, Logout, GetCurrentUser
    │   ├── Password/          ForgotPassword, ResetPassword, ChangePassword
    │   ├── Mfa/               SetupMfa, EnableMfa, DisableMfa, RecoveryCodes
    │   ├── Profile/           GetProfile, UpdateProfile, UpdatePreferences, ChangeEmail, ConfirmEmailChange
    │   ├── Phone/             AddPhone, VerifyPhone, RemovePhone          (DEF/R4)
    │   ├── External/          ChallengeExternal, ExternalCallback, LinkExternal, UnlinkExternal (R3)
    │   ├── Passkeys/          RegisterPasskey, LoginPasskey, ListPasskeys, RemovePasskey (DEF/R4)
    │   ├── Sessions/          GetSessions, RevokeSession, RevokeOtherSessions
    │   └── Account/           RequestAccountDeletion, CancelAccountDeletion
    ├── Todos/
    │   ├── Lifecycle/         Create, Get, GetTodos, Update, Complete, Reopen, Delete, Restore
    │   ├── Archive/           ArchiveTodo, UnarchiveTodo
    │   ├── Subtasks/          CreateSubtask, UpdateSubtask, DeleteSubtask, ReorderSubtasks
    │   ├── Bulk/              BulkUpdateTodos
    │   └── Views/             SavedViews (DEF)
    ├── Workspaces/
    │   ├── _Shared/           workspace response mappers, invite validation
    │   ├── WorkspaceLifecycle/ Create, GetMy, Get, Update, Archive, Delete, Transfer, AuditRead
    │   └── WorkspaceMembers/  Members, Role, Remove, Leave, Invitations
    ├── Collaboration/
    │   ├── Assignments/       AssignTodo, RemoveAssignee
    │   ├── AssignedTodos/     GetAssignedTodos
    │   ├── Comments/          AddComment, GetComments, UpdateComment, DeleteComment
    │   ├── Activity/          GetTodoActivity
    │   └── Watchers/          WatchTodo, UnwatchTodo
    ├── Organization/
    │   ├── Categories/        Create, Get, Update, Delete
    │   ├── Tags/              Create, Get, Update, Delete
    │   └── TodoTags/          AssignTag, RemoveTag
    ├── Scheduling/
    │   ├── Recurrence/        Create, Get, Update, Stop
    │   ├── Reminders/         Create, Get, Update, Delete
    │   └── Workers/           GenerateRecurringTodos, ProcessReminders
    ├── Notifications/
    │   ├── Inbox/             GetNotifications, GetUnreadCount, MarkAsRead, MarkAllAsRead
    │   ├── Preferences/       GetPreferences, UpdatePreferences
    │   └── Workers/           ProcessEmailQueue, ExpireInvitations
    ├── Reporting/
    │   ├── Dashboard/         GetPersonalDashboard, GetWorkspaceDashboard
    │   ├── Trends/            GetProductivityTrends
    │   ├── MemberSummary/     GetMemberSummary
    │   └── Export/            ExportTasksCsv, ExportTasksPdf
    └── Admin/
        ├── Users/             SearchUsers, GetUserDetails, DisableUser, ReactivateUser
        ├── Roles/             AssignGlobalRole
        ├── Audit/             GetAuditHistory, GetWorkspaceAudit
        └── Email/             GetEmailDeliveries
```

A slice that grows beyond roughly 250 lines becomes a folder with `Request.cs`, `Response.cs`, `Validator.cs`, `Handler.cs`, `Endpoint.cs`, but the static-class shape is the default for small slices.

## 4.3 Shared kernel and service contracts

These are the only cross-module entry points. Signatures are design contracts; implementation may add internal helpers, but no module may invent a parallel authorization or side-effect path.

```csharp
public enum WorkspaceRole { Owner, Admin, Member, Guest }

public enum WorkspacePermission
{
    WorkspaceUpdate, WorkspaceArchive, WorkspaceDelete, WorkspaceTransfer,
    MembersView, MembersInvite, MembersManage,
    TodoView, TodoCreate, TodoUpdate, TodoComplete, TodoDelete, TodoAssign,
    CommentCreate, CommentModerate, OrganizationManage,
    ReportsView, ReportsMembers, ReportsExport
}

public sealed record Membership(
    Guid WorkspaceId,
    Guid UserId,
    WorkspaceRole Role,
    bool IsActive,
    WorkspaceStatus WorkspaceStatus);

public interface IWorkspaceAccess
{
    Task<Membership?> GetMembershipAsync(Guid workspaceId, Guid userId, CancellationToken ct);
    bool Has(Membership membership, WorkspacePermission permission);
    IQueryable<Guid> ActiveWorkspaceIds(Guid userId);
}

public sealed record TodoAccessResult(
    AccessDecision View,
    AccessDecision Edit,
    AccessDecision Delete,
    Membership? Membership,
    bool IsAssigned);

public interface ITodoAccess
{
    // Pure rules. Used by tests and by GetAsync.
    TodoAccessResult Evaluate(TodoItem todo, Membership? membership, bool isAssigned, Guid userId);

    // Loads membership and active assignment as needed. A soft-deleted workspace returns Hidden.
    Task<TodoAccessResult> GetAsync(TodoItem todo, Guid userId, CancellationToken ct);

    // Mandatory base query for every list, search, export and dashboard.
    IQueryable<TodoItem> VisibleTo(IQueryable<TodoItem> todos, Guid userId);

    // Temporary R1 compatibility; removed after the retrofit.
    [Obsolete("Use GetAsync/Evaluate/VisibleTo.")]
    AccessDecision GetAccess(Guid todoOwnerUserId, Guid? currentUserId);
}

public interface IActivityWriter
{
    void Add(Guid todoId, Guid? workspaceId, Guid actorUserId, ActivityType type, object? data = null);
}

public interface IAuditWriter
{
    void Security(SecurityAuditType type, Guid? actorUserId, Guid? subjectUserId, object? data = null);
    void Workspace(Guid workspaceId, WorkspaceAuditType type, Guid? actorUserId, Guid? subjectUserId, object? data = null);
}

public interface IEmailQueue
{
    void Enqueue(EmailMessage message); // adds email_deliveries; never saves
}

public interface INotificationWriter
{
    Task NotifyAsync(NotificationDraft draft, CancellationToken ct); // adds notifications/email_deliveries; never saves
}

public sealed record NotificationDraft(
    Guid RecipientUserId,
    NotificationCategory Category,
    string TextKey,
    IReadOnlyDictionary<string, string> Args,
    string? LinkPath,
    string SourceKey);

public interface IReminderScheduler
{
    Task OnTodoDueChangedAsync(TodoItem todo, CancellationToken ct);
    Task SkipForTodoAsync(Guid todoId, string reason, CancellationToken ct);
    Task ReinstateForTodoAsync(Guid todoId, CancellationToken ct);
    Task CancelForMemberAsync(Guid workspaceId, Guid userId, CancellationToken ct);
}

public interface IRecurrenceCalculator
{
    DateTimeOffset? NextAfter(RecurrenceRule rule, DateTimeOffset afterUtc, out int? occurrenceNumber);
    DateTimeOffset GetOccurrence(RecurrenceRule rule, int occurrenceNumber);
}

// Identity and administration additions (R2/R4).
public interface ISessionService
{
    Task<UserSession> CreateAsync(Guid userId, HttpContext http, DateTimeOffset now, CancellationToken ct);
    Task<bool> IsActiveAsync(Guid sessionId, Guid userId, DateTimeOffset now, CancellationToken ct);
    Task RevokeAsync(Guid sessionId, Guid userId, string reason, CancellationToken ct);
    Task RevokeAllAsync(Guid userId, Guid? exceptSessionId, string reason, CancellationToken ct);
}

public interface IAccountService
{
    Task<ErrorOr<Guid>> RequestEmailChangeAsync(Guid userId, string newEmail, CancellationToken ct);
    Task<Result> ConfirmEmailChangeAsync(Guid userId, string token, CancellationToken ct);
    Task<Result> RequestDeletionAsync(Guid userId, string password, CancellationToken ct);
}

public interface IGlobalRoleGuard
{
    bool IsPlatformAdmin(ICurrentUser user);      // PlatformAdministrator
    bool IsSupportAdmin(ICurrentUser user);       // SupportAdministrator or PlatformAdministrator
    bool HasMfa(ICurrentUser user);               // amr=mfa
}
```

`VisibleTo` is the single most important security primitive. It MUST be used by every todo list, search, assigned-todos feed, export, dashboard and trend query. A missing filter is a release blocker.

Reference predicate (pseudo-query; implement with `IQueryable`, not in memory):

```csharp
todos.Where(t =>
    (t.WorkspaceId == null && t.OwnerUserId == userId)
    || (t.WorkspaceId != null
        && db.Workspaces.Any(w =>
            w.Id == t.WorkspaceId
            && w.Status != WorkspaceStatus.Deleted)
        && db.WorkspaceMembers.Any(m =>
            m.WorkspaceId == t.WorkspaceId
            && m.UserId == userId
            && m.Status == MemberStatus.Active)
        && (db.WorkspaceMembers.Any(m =>
                m.WorkspaceId == t.WorkspaceId
                && m.UserId == userId
                && m.Status == MemberStatus.Active
                && m.Role != WorkspaceRole.Guest)
            || db.TodoAssignees.Any(a =>
                a.TodoId == t.Id
                && a.AssigneeUserId == userId
                && a.UnassignedAt == null))));
```

The `Guest` branch is deliberately expressed as “not Guest OR assigned”. A Guest is not visible to a workspace todo until an active assignment exists. A non-member fails the first membership `Any`. The query must be the base of every list, never an optional filter.

## 4.4 Permission table (static code)

`RolePermissions` is a static class with no database table. Changing a role's permissions is a code change plus tests, not a migration.

| Permission | Owner | Admin | Member | Guest |
| --- | --- | --- | --- | --- |
| WorkspaceUpdate | Y | Y | - | - |
| WorkspaceArchive | Y | - | - | - |
| WorkspaceDelete | Y | - | - | - |
| WorkspaceTransfer | Y | - | - | - |
| MembersView | Y | Y | Y | - |
| MembersInvite | Y (Admin/Member/Guest) | Y (Member/Guest) | - | - |
| MembersManage | Y (Admin/Member/Guest) | Y (Member/Guest) | - | - |
| TodoView | Y (all) | Y (all) | Y (all) | assigned only |
| TodoCreate | Y | Y | Y | - |
| TodoUpdate | Y | Y | Y | - |
| TodoComplete | Y | Y | Y | - |
| TodoDelete | Y | Y | own only | - |
| TodoAssign | Y | Y | Y | - |
| CommentCreate | Y | Y | Y | assigned only |
| CommentModerate | Y | Y | - | - |
| OrganizationManage | Y | Y | - | - |
| ReportsView | Y | Y | - | - |
| ReportsMembers | Y | Y | - | - |
| ReportsExport | Y | Y | - | - |

Additional rules that are not simple permission lookups:

- The last active Owner cannot be removed, demoted or leave (`409 final_owner` or `409 owner_must_transfer`).
- An Admin cannot modify or remove another Admin or the Owner.
- A Guest can be assigned to a todo and, once assigned, can view and comment on it.
- Archived workspace: every mutating permission is denied; reads remain available to active members. `DeleteWorkspace` is the only mutation allowed.
- Editing or deleting one's own comment is always allowed for roles that can comment.
- Global roles are never consulted for workspace data (BR-WS-005).

## 4.5 Global role table

| Global role | Capability | MFA requirement |
| --- | --- | --- |
| `StandardUser` | Personal data and own workspaces. Default for every registered user. | No |
| `SupportAdministrator` | Read-only admin: search users, view details, read audit, read email delivery metadata. | No for reads; required for any write |
| `PlatformAdministrator` | Support rights plus disable/reactivate accounts and assign global roles. | **Yes**: writes require an `amr=mfa` claim |

Guards: an admin cannot change their own roles; the last active `PlatformAdministrator` cannot be removed or disabled; all changes are audited with before/after values; a disabled admin cannot act.

## 4.6 Vertical slice contract

Every slice follows the R1 shape and this order:

1. Endpoint validates antiforgery (filter or explicit call), then model shape via `ValidationFilter`.
2. Handler resolves the caller from `ICurrentUser`; identity never comes from the request body.
3. Handler loads the aggregate (respecting query filters).
4. Handler authorizes through `IWorkspaceAccess` / `ITodoAccess` / `IGlobalRoleGuard`; hidden → 404 before permission → 403.
5. Handler calls an entity method that enforces the invariant and returns `bool` when idempotent.
6. Handler writes side effects through shared writers (activity, audit, notification, email, reminders).
7. Handler calls `SaveChangesAsync` exactly once (read-only slices do not save).
8. Handler maps the result; endpoint sets status, `Location` and `ETag` where applicable.

If a slice must use set-based SQL (`ExecuteUpdateAsync`, `ExecuteDeleteAsync`), it wraps the whole body in `db.InTransactionAsync(...)`, so "one slice, one transaction" still holds. Raw SQL is allow-listed to cascade deletes, worker claiming and reporting queries.

## 4.7 Side-effect contract

Writers only add rows to the caller's `DbContext`. They never save. The slice saves once, so state and side effects are atomic.

| Side effect | Call in the slice | Rows written |
| --- | --- | --- |
| Todo history | `activity.Add(...)` | `todo_activities` |
| In-app notification and/or email | `await notify.NotifyAsync(...)` | `notifications`, `email_deliveries` |
| One-time-link email (invitation, confirmation, reset, email change) | `emailQueue.Enqueue(...)` | `email_deliveries` with encrypted payload |
| Security or workspace audit | `audit.Security(...)` / `audit.Workspace(...)` | `security_audit_events`, `workspace_audit_events` |
| Reminder upkeep | `await reminders.*` | `reminders` |
| Cascade (workspace delete, member removal) | set-based SQL inside `InTransactionAsync` | several tables |

Consequences:

- A slice that calls a writer and forgets `SaveChangesAsync` loses the side effect; the integration test asserts the row, so this is caught.
- A writer that saves commits a partial state; code review and a unit test on the writer prevent it.
- There is no outbox. If the process crashes after `SaveChangesAsync` and before an external email send, the `email_deliveries` row is already durable and the worker retries it. That is the durability boundary.

## 4.8 Read models and projections

There are no read tables. Reporting reads operational tables. List slices project directly with `Select` to avoid N+1 queries:

- one query for the page of rows;
- at most one batched query for child collections (tags, assignees, subtasks);
- no query inside a loop.

Every list MUST have a deterministic `OrderBy(..., ThenBy(x => x.Id))` and a page-size maximum.

## 4.9 Module dependency matrix

| Module | May read/write its own tables | May call | Must not call |
| --- | --- | --- | --- |
| Identity | `asp_net_users`, `user_sessions`, `security_audit_events`, Identity tables | IAuditWriter, IEmailQueue, ISessionService | Workspace / todo feature types |
| Todos | `todo_items`, `subtasks` | ITodoAccess, IWorkspaceAccess, IActivityWriter, IReminderScheduler, INotificationWriter | Workspace feature types |
| Workspaces | workspaces, members, invitations, workspace audit | IWorkspaceAccess, IAuditWriter, IEmailQueue, INotificationWriter, IReminderScheduler | Collaboration feature types |
| Collaboration | assignees, comments, revisions, watchers, activities | ITodoAccess, IWorkspaceAccess, IActivityWriter, INotificationWriter | Workspace feature types |
| Organization | categories, tags, todo_tags | ITodoAccess, IWorkspaceAccess, IAuditWriter | Workspace feature types |
| Scheduling | recurrence_rules, scheduled_occurrences, reminders, generated todos | ITodoAccess, IWorkspaceAccess, IReminderScheduler, IRecurrenceCalculator, INotificationWriter | Workspace feature types |
| Notifications | notifications, preferences, email_deliveries | IEmailQueue, template renderer, user profile read | Any mutating feature |
| Reporting | none (read-only) | ITodoAccess.VisibleTo, IWorkspaceAccess | Any writer |
| Admin | `asp_net_users`, `user_sessions`, `security_audit_events`, Identity role tables | IGlobalRoleGuard, ISessionService, IAuditWriter | Workspace data except through shared services |

## 4.10 Error mapping

`ErrorOr<T>` and `Error` from R1 are reused.

- `ErrorKind.Validation` → 400; `Unauthenticated` → 401; `Forbidden` → 403; `NotFound` → 404; `Conflict` → 409; `Gone` → 410; `PayloadTooLarge` → 413; `TooManyRequests` → 429; `Unexpected` → 500.
- `detail` is safe for display and never contains SQL, stack traces, emails, tokens or internal IDs.
- `correlationId` is the trace ID and `X-Correlation-Id` header.
- Slice-specific codes are in Appendix A.

## 4.11 Naming and enum conventions

- Logical entity names are singular (`Workspace`, `WorkspaceMember`); tables are plural snake_case (`workspaces`, `workspace_members`).
- Enums are stored as text with `CHECK`; JSON strings are PascalCase.
- Status properties are enums, not strings, in C#. Mapping is `.HasConversion<string>()`.
- Timestamps end in `At`; local recurrence columns end in `_local`; time-zone columns end in `_time_zone_id` or `time_zone_id`.
- Booleans use `is_` or a past-participle (`is_read`, `unassigned_at`).

# 5. Domain Model and Database Schema

## 5.1 Schema conventions and table inventory

- Schema `app`; snake_case physical names; `uuid` primary keys generated in code with `Guid.CreateVersion7()`.
- `timestamptz` for instants; `timestamp without time zone` only for local recurrence slots and local start times.
- Enum columns are `text` with `CHECK`.
- Soft delete only where specified. Audit tables are insert-only for the application role.
- `xmin` is a PostgreSQL system column; it is not created by migrations. When an entity has `Version`, EF maps it to the existing `xmin` column. New mutable resources that expose ETags add `Version` in the entity and the EF mapping, not a physical `version` column.
- FKs: `CASCADE` only for child rows meaningless without the parent (comment revisions, watchers, todo_tags, subtasks); `RESTRICT` for business data; `SET NULL` for optional references. Users are never hard-deleted except the account-purge job.
- Identity tables already exist from R1. This increment adds columns and two tables, not a replacement.

New or changed tables:

| Module | Tables |
| --- | --- |
| Identity | `asp_net_users` (columns), `user_sessions` (existing), `security_audit_events` (new), ASP.NET Identity role/login/token tables (existing) |
| Todos | `todo_items` (columns/indexes), `subtasks` (new) |
| Workspaces | `workspaces`, `workspace_members`, `workspace_invitations`, `workspace_audit_events` |
| Organization | `categories`, `tags`, `todo_tags` |
| Collaboration | `todo_assignees`, `todo_comments`, `todo_comment_revisions`, `todo_watchers`, `todo_activities` |
| Scheduling | `recurrence_rules`, `scheduled_occurrences`, `reminders` |
| Notifications | `notifications`, `notification_preferences`, `email_deliveries`, `idempotency_keys` |
| Reporting | none (indexes only) |

Tables intentionally **not** in this document: any outbox/inbox/projection table (X-01, X-03), saved views (deferred), attachments, and per-module schemas.

## 5.2 Identity extensions and audit

### 5.2.1 `asp_net_users` extension columns

ASP.NET Core Identity owns the base table. The application adds these columns in R2 with safe defaults:

```sql
ALTER TABLE app.asp_net_users
  ADD COLUMN display_name      text        NOT NULL DEFAULT '',
  ADD COLUMN avatar_url        text        NULL,
  ADD COLUMN time_zone_id      text        NOT NULL DEFAULT 'UTC',
  ADD COLUMN locale            text        NOT NULL DEFAULT 'en',
  ADD COLUMN status            text        NOT NULL DEFAULT 'Active',
  ADD COLUMN disabled_at       timestamptz NULL,
  ADD COLUMN disabled_reason   text        NULL,
  ADD COLUMN disabled_by_user_id uuid      NULL,
  ADD COLUMN deletion_requested_at timestamptz NULL,
  ADD COLUMN anonymized_at     timestamptz NULL,
  ADD COLUMN created_at        timestamptz NOT NULL DEFAULT now(),
  ADD COLUMN updated_at        timestamptz NOT NULL DEFAULT now();

ALTER TABLE app.asp_net_users
  ADD CONSTRAINT ck_users_display_name CHECK (char_length(display_name) <= 100),
  ADD CONSTRAINT ck_users_avatar      CHECK (avatar_url IS NULL OR char_length(avatar_url) <= 500),
  ADD CONSTRAINT ck_users_status      CHECK (status IN ('Active','Disabled','PendingDeletion','Deleted')),
  ADD CONSTRAINT ck_users_disabled    CHECK ((status = 'Disabled') = (disabled_at IS NOT NULL)),
  ADD CONSTRAINT ck_users_deletion    CHECK (status IN ('PendingDeletion','Deleted') OR deletion_requested_at IS NULL),
  ADD CONSTRAINT ck_users_anonymized  CHECK ((status = 'Deleted') = (anonymized_at IS NOT NULL));

CREATE INDEX ix_users_status ON app.asp_net_users (status) WHERE status <> 'Active';
CREATE INDEX ix_users_created ON app.asp_net_users (created_at DESC);
```

`display_name` is backfilled from `user_name`/email local-part for existing rows, then the default is dropped in a follow-up migration. `time_zone_id` is validated against the TZDB at the API boundary and by a trigger or application check; it is not a database enum because the TZDB evolves.

`status='Deleted'` is an **anonymized tombstone**, not a hard-deleted row. Account purge removes personal todos, sessions, notifications, external logins and roles, then overwrites the user row with a non-routable email, `display_name='Deleted user'`, `avatar_url=NULL`, `password_hash=NULL`, `two_factor_enabled=false`, a fresh security stamp and `anonymized_at=now`. The row is retained because `todo_comments.author_user_id`, `workspace_members.user_id`, `todo_assignees.assignee_user_id` and `workspace_invitations.accepted_by_user_id` reference it; comment history and workspace attribution stay readable as “Deleted user”. Deleted users cannot authenticate and are excluded from admin search by default.

Global roles use the existing Identity role tables (`asp_net_roles`, `asp_net_user_roles`) with role names `StandardUser`, `SupportAdministrator`, `PlatformAdministrator`. No new role table.

### 5.2.2 `user_sessions`

Existing R1 table; this increment uses it fully:

```sql
-- Already created in R1; shown for completeness.
CREATE TABLE app.user_sessions (
  id             uuid PRIMARY KEY,                    -- value of the 'sid' claim
  user_id        uuid        NOT NULL REFERENCES app.asp_net_users(id) ON DELETE CASCADE,
  created_at     timestamptz NOT NULL,
  last_seen_at   timestamptz NOT NULL,
  expires_at     timestamptz NOT NULL,
  revoked_at     timestamptz NULL,
  revoked_reason text        NULL,  -- UserLogout, UserRevoked, PasswordChanged, AdminDisabled, Compromise, AccountDeleted
  ip_address     inet        NULL,
  user_agent     text        NULL,
  is_persistent  boolean     NOT NULL
);
CREATE INDEX ix_user_sessions_active ON app.user_sessions (user_id) WHERE revoked_at IS NULL;
```

Session validation in the cookie handler checks `revoked_at IS NULL`, `expires_at > now`, and the Identity security stamp. Changing a password, disabling an account, deleting an account, or choosing "revoke all" updates/revokes rows in the same transaction.

### 5.2.3 `security_audit_events`

```sql
CREATE TABLE app.security_audit_events (               -- insert-only for the application role
  id              uuid PRIMARY KEY,
  occurred_at     timestamptz NOT NULL,
  event_type      text        NOT NULL,
  actor_user_id   uuid        NULL,   -- no FK: audit survives account purge
  subject_user_id uuid        NULL,
  ip_address      inet        NULL,
  correlation_id  text        NULL,
  data            jsonb       NOT NULL DEFAULT '{}'
);
CREATE INDEX ix_sae_time    ON app.security_audit_events (occurred_at DESC);
CREATE INDEX ix_sae_subject ON app.security_audit_events (subject_user_id, occurred_at DESC);
CREATE INDEX ix_sae_type    ON app.security_audit_events (event_type, occurred_at DESC);
```

Event types: `LoginSucceeded`, `LoginFailed`, `AccountLockedOut`, `PasswordChanged`, `PasswordResetRequested`, `PasswordResetCompleted`, `EmailChangeRequested`, `EmailChanged`, `MfaEnabled`, `MfaDisabled`, `RecoveryCodesRegenerated`, `RecoveryCodeUsed`, `ExternalLoginLinked`, `ExternalLoginUnlinked`, `PasskeyRegistered`, `PasskeyRemoved`, `SessionRevoked`, `AllSessionsRevoked`, `AccountRegistered`, `EmailConfirmed`, `AccountDisabled`, `AccountReactivated`, `AccountDeletionRequested`, `AccountDeleted`, `GlobalRoleAssigned`, `GlobalRoleRemoved`, `AdminUserSearched`, `PhoneAdded`, `PhoneVerified`, `PhoneRemoved`.

`data` is an allow-listed JSON object. It never contains passwords, tokens, recovery codes, email bodies or full IP addresses beyond the dedicated `ip_address` column.

## 5.3 Workspaces

```sql
CREATE TABLE app.workspaces (
  id            uuid PRIMARY KEY,
  name          text        NOT NULL,
  description   text        NULL,
  owner_user_id uuid        NOT NULL REFERENCES app.asp_net_users(id),
  status        text        NOT NULL DEFAULT 'Active',
  settings      jsonb       NOT NULL DEFAULT '{}',
  archived_at   timestamptz NULL,
  deleted_at    timestamptz NULL,
  created_at    timestamptz NOT NULL,
  updated_at    timestamptz NOT NULL,
  CONSTRAINT ck_workspaces_name   CHECK (char_length(name) BETWEEN 1 AND 100),
  CONSTRAINT ck_workspaces_desc   CHECK (description IS NULL OR char_length(description) <= 1000),
  CONSTRAINT ck_workspaces_status CHECK (status IN ('Active','Archived','Deleted')),
  CONSTRAINT ck_workspaces_archived
    CHECK ((status = 'Archived' AND archived_at IS NOT NULL)
        OR (status <> 'Archived' AND archived_at IS NULL)),
  CONSTRAINT ck_workspaces_deleted
    CHECK ((status = 'Deleted') = (deleted_at IS NOT NULL))
);

CREATE INDEX ix_workspaces_owner  ON app.workspaces (owner_user_id) WHERE status <> 'Deleted';
CREATE INDEX ix_workspaces_status ON app.workspaces (status) WHERE deleted_at IS NULL;
```

`Workspace.Version` maps to `xmin` for `ETag`. `settings` is reserved for future defaults and MUST NOT contain secrets; it is not exposed by the API in this release.

```sql
CREATE TABLE app.workspace_members (
  id                 uuid PRIMARY KEY,
  workspace_id       uuid        NOT NULL REFERENCES app.workspaces(id) ON DELETE RESTRICT,
  user_id            uuid        NOT NULL REFERENCES app.asp_net_users(id) ON DELETE RESTRICT,
  role               text        NOT NULL,
  status             text        NOT NULL DEFAULT 'Active',
  joined_at          timestamptz NOT NULL,
  ended_at           timestamptz NULL,
  removed_by_user_id uuid        NULL REFERENCES app.asp_net_users(id) ON DELETE SET NULL,
  CONSTRAINT ck_wm_role   CHECK (role IN ('Owner','Admin','Member','Guest')),
  CONSTRAINT ck_wm_status CHECK (status IN ('Active','Removed','Left')),
  CONSTRAINT ck_wm_ended  CHECK ((status = 'Active') = (ended_at IS NULL)),
  CONSTRAINT ck_wm_remover CHECK ((status = 'Removed') OR (removed_by_user_id IS NULL))
);

CREATE UNIQUE INDEX ux_wm_active    ON app.workspace_members (workspace_id, user_id) WHERE status = 'Active';
CREATE UNIQUE INDEX ux_wm_one_owner ON app.workspace_members (workspace_id) WHERE role = 'Owner' AND status = 'Active';
CREATE INDEX ix_wm_user             ON app.workspace_members (user_id, status);
CREATE INDEX ix_wm_ws_role          ON app.workspace_members (workspace_id, role, status);
```

`WorkspaceMember.Version` maps to `xmin` for internal optimistic concurrency; the role-change endpoint does not require `If-Match` (see §9.1 and OD-05), but a stale update returns `409 concurrency_conflict`.

```sql
CREATE TABLE app.workspace_invitations (
  id                  uuid PRIMARY KEY,
  workspace_id        uuid        NOT NULL REFERENCES app.workspaces(id) ON DELETE RESTRICT,
  email_normalized    text        NOT NULL,
  role                text        NOT NULL,
  token_hash          bytea       NOT NULL,
  status              text        NOT NULL DEFAULT 'Pending',
  invited_by_user_id  uuid        NOT NULL REFERENCES app.asp_net_users(id) ON DELETE RESTRICT,
  expires_at          timestamptz NOT NULL,
  accepted_by_user_id uuid        NULL REFERENCES app.asp_net_users(id) ON DELETE SET NULL,
  accepted_at         timestamptz NULL,
  resolved_at         timestamptz NULL,
  created_at          timestamptz NOT NULL,
  updated_at          timestamptz NOT NULL,
  CONSTRAINT ck_wi_role   CHECK (role IN ('Admin','Member','Guest')),
  CONSTRAINT ck_wi_status CHECK (status IN ('Pending','Accepted','Rejected','Cancelled','Expired')),
  CONSTRAINT ck_wi_email  CHECK (char_length(email_normalized) BETWEEN 3 AND 254),
  CONSTRAINT ck_wi_accept CHECK ((status = 'Accepted') = (accepted_at IS NOT NULL)),
  CONSTRAINT ck_wi_resolved CHECK (
      (status = 'Pending' AND resolved_at IS NULL)
      OR (status <> 'Pending' AND resolved_at IS NOT NULL))
);

CREATE UNIQUE INDEX ux_wi_token    ON app.workspace_invitations (token_hash);
CREATE UNIQUE INDEX ux_wi_pending  ON app.workspace_invitations (workspace_id, email_normalized) WHERE status = 'Pending';
CREATE INDEX ix_wi_email           ON app.workspace_invitations (email_normalized, status);
CREATE INDEX ix_wi_expiry          ON app.workspace_invitations (expires_at) WHERE status = 'Pending';
```

The raw invitation token is never stored in this table. `token_hash` is SHA-256 of 32 random bytes encoded base64url. The raw token exists only in the encrypted `email_deliveries.protected_payload` and in the email body.

```sql
CREATE TABLE app.workspace_audit_events (
  id              uuid PRIMARY KEY,
  workspace_id    uuid        NOT NULL,   -- intentionally no FK: audit survives workspace purge
  occurred_at     timestamptz NOT NULL,
  event_type      text        NOT NULL,
  actor_user_id   uuid        NULL,       -- no FK: audit survives account purge
  subject_user_id uuid        NULL,
  correlation_id  text        NULL,
  data            jsonb       NOT NULL DEFAULT '{}'
);
CREATE INDEX ix_wae_ws_time ON app.workspace_audit_events (workspace_id, occurred_at DESC);
CREATE INDEX ix_wae_type    ON app.workspace_audit_events (workspace_id, event_type, occurred_at DESC);
```

Workspace audit event types: `WorkspaceCreated`, `WorkspaceUpdated`, `WorkspaceArchived`, `WorkspaceDeleted`, `OwnershipTransferred`, `MemberInvited`, `InvitationResent`, `InvitationCancelled`, `InvitationExpired`, `InvitationAccepted`, `InvitationRejected`, `MemberRoleChanged`, `MemberRemoved`, `MemberLeft`, `OrganizationChanged`.

## 5.4 Organization

Categories and tags share shape and rules. A scope is `Personal` (owner only) or `Workspace` (workspace only). A personal category/tag cannot be used on a workspace todo and vice versa.

```sql
CREATE TABLE app.categories (
  id            uuid PRIMARY KEY,
  name          text        NOT NULL,
  scope         text        NOT NULL,
  owner_user_id uuid        NULL REFERENCES app.asp_net_users(id) ON DELETE RESTRICT,
  workspace_id  uuid        NULL REFERENCES app.workspaces(id) ON DELETE RESTRICT,
  color         text        NULL,
  created_at    timestamptz NOT NULL,
  updated_at    timestamptz NOT NULL,
  deleted_at    timestamptz NULL,
  CONSTRAINT ck_cat_name  CHECK (char_length(name) BETWEEN 1 AND 50),
  CONSTRAINT ck_cat_color CHECK (color IS NULL OR color ~ '^#[0-9A-Fa-f]{6}$'),
  CONSTRAINT ck_cat_scope CHECK (
      (scope = 'Personal' AND owner_user_id IS NOT NULL AND workspace_id IS NULL)
      OR (scope = 'Workspace' AND workspace_id IS NOT NULL))
);
CREATE UNIQUE INDEX ux_categories_name
  ON app.categories (scope, coalesce(workspace_id, owner_user_id), lower(name))
  WHERE deleted_at IS NULL;
CREATE INDEX ix_categories_scope ON app.categories (workspace_id, deleted_at);
CREATE INDEX ix_categories_owner ON app.categories (owner_user_id, deleted_at);

CREATE TABLE app.tags (
  id            uuid PRIMARY KEY,
  name          text        NOT NULL,
  scope         text        NOT NULL,
  owner_user_id uuid        NULL REFERENCES app.asp_net_users(id) ON DELETE RESTRICT,
  workspace_id  uuid        NULL REFERENCES app.workspaces(id) ON DELETE RESTRICT,
  color         text        NULL,
  created_at    timestamptz NOT NULL,
  updated_at    timestamptz NOT NULL,
  deleted_at    timestamptz NULL,
  CONSTRAINT ck_tag_name  CHECK (char_length(name) BETWEEN 1 AND 50),
  CONSTRAINT ck_tag_color CHECK (color IS NULL OR color ~ '^#[0-9A-Fa-f]{6}$'),
  CONSTRAINT ck_tag_scope CHECK (
      (scope = 'Personal' AND owner_user_id IS NOT NULL AND workspace_id IS NULL)
      OR (scope = 'Workspace' AND workspace_id IS NOT NULL))
);
CREATE UNIQUE INDEX ux_tags_name
  ON app.tags (scope, coalesce(workspace_id, owner_user_id), lower(name))
  WHERE deleted_at IS NULL;
CREATE INDEX ix_tags_scope ON app.tags (workspace_id, deleted_at);
CREATE INDEX ix_tags_owner ON app.tags (owner_user_id, deleted_at);
```

`Category.Version` and `Tag.Version` map to `xmin` for `ETag` on `PATCH`. Scope is immutable; a request that tries to change it returns `400 scope_immutable`.

```sql
CREATE TABLE app.todo_tags (
  todo_id           uuid        NOT NULL REFERENCES app.todo_items(id) ON DELETE CASCADE,
  tag_id            uuid        NOT NULL REFERENCES app.tags(id) ON DELETE CASCADE,
  tagged_by_user_id uuid        NOT NULL REFERENCES app.asp_net_users(id) ON DELETE RESTRICT,
  tagged_at         timestamptz NOT NULL,
  PRIMARY KEY (todo_id, tag_id)
);
CREATE INDEX ix_todo_tags_tag ON app.todo_tags (tag_id);
```

## 5.5 Todos and subtasks

`todo_items` already exists from R1 with `workspace_id` and `category_id` columns but no FKs. This increment adds the FKs, recurrence columns, subtasks and missing indexes.

```sql
ALTER TABLE app.todo_items
  ADD COLUMN recurrence_rule_id uuid NULL,
  ADD COLUMN occurrence_number  integer NULL;

ALTER TABLE app.todo_items
  ADD CONSTRAINT fk_todo_workspace
    FOREIGN KEY (workspace_id) REFERENCES app.workspaces(id) ON DELETE RESTRICT,
  ADD CONSTRAINT fk_todo_category
    FOREIGN KEY (category_id) REFERENCES app.categories(id) ON DELETE SET NULL,
  ADD CONSTRAINT ck_todo_occurrence
    CHECK ((recurrence_rule_id IS NULL) = (occurrence_number IS NULL));

-- Added after recurrence_rules exists (migration order in §13).
ALTER TABLE app.todo_items
  ADD CONSTRAINT fk_todo_rule
    FOREIGN KEY (recurrence_rule_id) REFERENCES app.recurrence_rules(id) ON DELETE SET NULL;

CREATE UNIQUE INDEX ux_todo_occurrence
  ON app.todo_items (recurrence_rule_id, occurrence_number)
  WHERE recurrence_rule_id IS NOT NULL;

CREATE INDEX ix_todo_workspace
  ON app.todo_items (workspace_id, status, due_at)
  WHERE workspace_id IS NOT NULL AND deleted_at IS NULL AND archived_at IS NULL;
CREATE INDEX ix_todo_ws_owner
  ON app.todo_items (workspace_id, owner_user_id)
  WHERE workspace_id IS NOT NULL;
CREATE INDEX ix_todo_category
  ON app.todo_items (category_id)
  WHERE category_id IS NOT NULL;
CREATE INDEX ix_todo_search
  ON app.todo_items USING gin (to_tsvector('simple', title || ' ' || coalesce(description, '')));
CREATE INDEX ix_todo_archived
  ON app.todo_items (owner_user_id, archived_at)
  WHERE archived_at IS NOT NULL AND deleted_at IS NULL;
```

Existing R1 indexes are aligned with TTD predicates in the same migration (IDs and names preserved):

| Index | New definition |
| --- | --- |
| `ix_todo_personal` | `(owner_user_id, status, due_at) WHERE workspace_id IS NULL AND deleted_at IS NULL AND archived_at IS NULL` |
| `ix_todo_due` | `(due_at) WHERE status <> 'Completed' AND deleted_at IS NULL` |
| `ix_todo_completed` | `(owner_user_id, completed_at) WHERE completed_at IS NOT NULL AND deleted_at IS NULL` |
| `ix_todo_deleted` | `(owner_user_id, deleted_at) WHERE deleted_at IS NOT NULL` |

`ux_todo_occurrence` is the database guarantee that a recurrence cannot generate the same occurrence twice. `workspace_id` is immutable after creation; a request that tries to change it returns `400 workspace_immutable`.

```sql
CREATE TABLE app.subtasks (
  id           uuid PRIMARY KEY,
  todo_id      uuid        NOT NULL REFERENCES app.todo_items(id) ON DELETE CASCADE,
  title        text        NOT NULL,
  is_completed boolean     NOT NULL DEFAULT false,
  completed_at timestamptz NULL,
  sort_order   integer     NOT NULL,
  created_at   timestamptz NOT NULL,
  updated_at   timestamptz NOT NULL,
  CONSTRAINT ck_subtask_title CHECK (char_length(title) BETWEEN 1 AND 200),
  CONSTRAINT ck_subtask_done  CHECK (is_completed = (completed_at IS NOT NULL)),
  CONSTRAINT ux_subtask_sort  UNIQUE (todo_id, sort_order) DEFERRABLE INITIALLY DEFERRED
);
CREATE INDEX ix_subtask_todo ON app.subtasks (todo_id, sort_order);
```

Constraints: maximum 100 subtasks per todo (application + `409 too_many_subtasks`); reorder sends the exact set of ids; `sort_order = 1024 * position` so future inserts can fit between rows; completing all subtasks does **not** complete the parent (TD-V2-11).

## 5.6 Collaboration

```sql
CREATE TABLE app.todo_assignees (
  id uuid PRIMARY KEY,
  todo_id uuid NOT NULL REFERENCES app.todo_items(id),
  workspace_id uuid NOT NULL REFERENCES app.workspaces(id),
  assignee_user_id uuid NOT NULL REFERENCES app.asp_net_users(id),
  assigned_by_user_id uuid NOT NULL REFERENCES app.asp_net_users(id),
  assigned_at timestamptz NOT NULL,
  unassigned_at timestamptz NULL,
  unassigned_by_user_id uuid NULL REFERENCES app.asp_net_users(id)
);
CREATE UNIQUE INDEX ux_assignee_active ON app.todo_assignees (todo_id, assignee_user_id) WHERE unassigned_at IS NULL;
CREATE INDEX ix_assignee_user ON app.todo_assignees (assignee_user_id, workspace_id) WHERE unassigned_at IS NULL;
CREATE INDEX ix_assignee_todo ON app.todo_assignees (todo_id) WHERE unassigned_at IS NULL;

CREATE TABLE app.todo_comments (
  id uuid PRIMARY KEY,
  todo_id uuid NOT NULL REFERENCES app.todo_items(id),
  workspace_id uuid NOT NULL REFERENCES app.workspaces(id),
  author_user_id uuid NOT NULL REFERENCES app.asp_net_users(id),
  body text NOT NULL,
  mentioned_user_ids uuid[] NOT NULL DEFAULT '{}',
  created_at timestamptz NOT NULL,
  edited_at timestamptz NULL,
  deleted_at timestamptz NULL,
  deleted_by_user_id uuid NULL REFERENCES app.asp_net_users(id),
  CONSTRAINT ck_comment_body CHECK (char_length(body) BETWEEN 1 AND 5000)
);
CREATE INDEX ix_comment_todo ON app.todo_comments (todo_id, created_at, id) WHERE deleted_at IS NULL;

CREATE TABLE app.todo_comment_revisions (
  id uuid PRIMARY KEY,
  comment_id uuid NOT NULL REFERENCES app.todo_comments(id) ON DELETE CASCADE,
  body text NOT NULL,
  revised_at timestamptz NOT NULL
);
CREATE INDEX ix_comment_revision ON app.todo_comment_revisions (comment_id, revised_at);

CREATE TABLE app.todo_watchers (
  todo_id uuid NOT NULL REFERENCES app.todo_items(id) ON DELETE CASCADE,
  user_id uuid NOT NULL REFERENCES app.asp_net_users(id) ON DELETE CASCADE,
  created_at timestamptz NOT NULL,
  PRIMARY KEY (todo_id, user_id)
);
CREATE INDEX ix_watcher_user ON app.todo_watchers (user_id);

CREATE TABLE app.todo_activities (
  id uuid PRIMARY KEY,                                  -- append-only
  todo_id uuid NOT NULL REFERENCES app.todo_items(id),
  workspace_id uuid NULL REFERENCES app.workspaces(id),
  actor_user_id uuid NULL,                              -- no FK: history survives purge
  activity_type text NOT NULL,
  data jsonb NOT NULL DEFAULT '{}',
  occurred_at timestamptz NOT NULL
);
CREATE INDEX ix_activity_todo ON app.todo_activities (todo_id, occurred_at, id);
CREATE INDEX ix_activity_ws ON app.todo_activities (workspace_id, occurred_at DESC) WHERE workspace_id IS NOT NULL;
```

Activity types: `TodoCreated`, `TodoUpdated`, `TodoCompleted`, `TodoReopened`, `TodoDeleted`, `TodoRestored`, `TodoArchived`, `TodoUnarchived`, `SubtaskAdded`, `SubtaskUpdated`, `SubtaskCompleted`, `SubtaskDeleted`, `SubtaskReordered`, `TodoAssigned`, `TodoUnassigned`, `CommentAdded`, `CommentEdited`, `CommentDeleted`.

## 5.7 Scheduling

```sql
CREATE TABLE app.recurrence_rules (
  id uuid PRIMARY KEY,
  template_todo_id uuid NOT NULL REFERENCES app.todo_items(id),
  workspace_id uuid NULL REFERENCES app.workspaces(id),
  owner_user_id uuid NOT NULL REFERENCES app.asp_net_users(id),
  frequency text NOT NULL,
  interval_count integer NOT NULL DEFAULT 1,
  by_weekdays smallint[] NULL,            -- ISO 1=Mon..7=Sun
  by_month_day smallint NULL,             -- 1..31 or -1 (last day)
  start_local timestamp NOT NULL,
  time_zone_id text NOT NULL,
  ends_on_local date NULL,
  max_occurrences integer NULL,
  generation_policy text NOT NULL DEFAULT 'OnSchedule',   -- OnSchedule or AfterCompletion
  status text NOT NULL DEFAULT 'Active',                  -- Active, Paused, Ended
  occurrences_generated integer NOT NULL DEFAULT 0,
  next_occurrence_utc timestamptz NULL,
  claimed_by text NULL,
  claimed_until timestamptz NULL,
  last_error text NULL,
  created_at timestamptz NOT NULL,
  updated_at timestamptz NOT NULL,
  CONSTRAINT ck_rr_frequency CHECK (frequency IN ('Daily','Weekly','Monthly','Yearly')),
  CONSTRAINT ck_rr_interval  CHECK (interval_count BETWEEN 1 AND 365),
  CONSTRAINT ck_rr_weekly    CHECK (frequency <> 'Weekly' OR by_weekdays IS NOT NULL),
  CONSTRAINT ck_rr_policy    CHECK (generation_policy IN ('OnSchedule','AfterCompletion')),
  CONSTRAINT ck_rr_status    CHECK (status IN ('Active','Paused','Ended')),
  CONSTRAINT ck_rr_end       CHECK (NOT (ends_on_local IS NOT NULL AND max_occurrences IS NOT NULL)),
  CONSTRAINT ck_rr_weekdays  CHECK (by_weekdays IS NULL OR
      (array_length(by_weekdays, 1) BETWEEN 1 AND 7
       AND by_weekdays <@ ARRAY[1,2,3,4,5,6,7]::smallint[]))
);
CREATE UNIQUE INDEX ux_rr_template ON app.recurrence_rules (template_todo_id) WHERE status <> 'Ended';
CREATE INDEX ix_rr_due ON app.recurrence_rules (next_occurrence_utc) WHERE status = 'Active';
ALTER TABLE app.todo_items ADD CONSTRAINT fk_todo_rule FOREIGN KEY (recurrence_rule_id)
  REFERENCES app.recurrence_rules(id) ON DELETE SET NULL;

CREATE TABLE app.scheduled_occurrences (
  recurrence_rule_id uuid NOT NULL REFERENCES app.recurrence_rules(id),
  occurrence_number integer NOT NULL,
  scheduled_for_utc timestamptz NOT NULL,
  generated_todo_id uuid NULL REFERENCES app.todo_items(id),
  status text NOT NULL,                   -- Generated, Failed, Skipped
  error text NULL,
  generated_at timestamptz NULL,
  PRIMARY KEY (recurrence_rule_id, occurrence_number),
  CONSTRAINT ck_so_status CHECK (status IN ('Generated','Failed','Skipped'))
);
CREATE INDEX ix_so_generated ON app.scheduled_occurrences (generated_todo_id) WHERE generated_todo_id IS NOT NULL;

CREATE TABLE app.reminders (
  id uuid PRIMARY KEY,
  todo_id uuid NOT NULL REFERENCES app.todo_items(id),
  workspace_id uuid NULL REFERENCES app.workspaces(id),
  recipient_user_id uuid NOT NULL REFERENCES app.asp_net_users(id),
  created_by_user_id uuid NOT NULL REFERENCES app.asp_net_users(id),
  kind text NOT NULL,
  remind_at_input_utc timestamptz NULL,
  offset_minutes integer NULL,
  remind_at_utc timestamptz NOT NULL,
  status text NOT NULL DEFAULT 'Scheduled',
  claimed_by text NULL,
  claimed_until timestamptz NULL,
  attempts integer NOT NULL DEFAULT 0,
  created_at timestamptz NOT NULL,
  updated_at timestamptz NOT NULL,
  processed_at timestamptz NULL,
  CONSTRAINT ck_rem_kind   CHECK (kind IN ('Absolute','BeforeDue')),
  CONSTRAINT ck_rem_status CHECK (status IN ('Scheduled','Processing','Sent','Cancelled','Skipped','Failed')),
  CONSTRAINT ck_rem_input  CHECK ((kind = 'Absolute' AND remind_at_input_utc IS NOT NULL)
                               OR (kind = 'BeforeDue' AND offset_minutes BETWEEN 1 AND 40320))
);
CREATE INDEX ix_rem_due  ON app.reminders (remind_at_utc) WHERE status = 'Scheduled';
CREATE INDEX ix_rem_todo ON app.reminders (todo_id);
CREATE UNIQUE INDEX ux_rem_dedupe ON app.reminders (todo_id, recipient_user_id, kind, remind_at_utc)
  WHERE status IN ('Scheduled','Processing');
```

## 5.8 Notifications and email queue

```sql
CREATE TABLE app.notifications (
  id uuid PRIMARY KEY,
  recipient_user_id uuid NOT NULL REFERENCES app.asp_net_users(id) ON DELETE CASCADE,
  category text NOT NULL,
  title text NOT NULL,
  body text NOT NULL,
  link_path text NULL,
  data jsonb NOT NULL DEFAULT '{}',
  source_key text NOT NULL,
  is_read boolean NOT NULL DEFAULT false,
  read_at timestamptz NULL,
  created_at timestamptz NOT NULL,
  CONSTRAINT ck_notif_read CHECK (is_read = (read_at IS NOT NULL)),
  CONSTRAINT ux_notif_dedupe UNIQUE (recipient_user_id, source_key, category)
);
CREATE INDEX ix_notif_inbox  ON app.notifications (recipient_user_id, created_at DESC, id);
CREATE INDEX ix_notif_unread ON app.notifications (recipient_user_id) WHERE is_read = false;

CREATE TABLE app.notification_preferences (
  user_id uuid NOT NULL REFERENCES app.asp_net_users(id) ON DELETE CASCADE,
  category text NOT NULL,
  in_app_enabled boolean NOT NULL DEFAULT true,
  email_enabled boolean NOT NULL DEFAULT true,
  updated_at timestamptz NOT NULL,
  PRIMARY KEY (user_id, category)
);

CREATE TABLE app.email_deliveries (                    -- the only queue in the system
  id uuid PRIMARY KEY,
  notification_id uuid NULL REFERENCES app.notifications(id) ON DELETE SET NULL,
  recipient_user_id uuid NULL,
  to_address text NOT NULL,
  template_key text NOT NULL,
  locale text NOT NULL DEFAULT 'en',
  subject text NOT NULL,
  protected_payload bytea NULL,
  status text NOT NULL DEFAULT 'Queued',
  attempt_count integer NOT NULL DEFAULT 0,
  next_attempt_at timestamptz NOT NULL,
  claimed_by text NULL,
  claimed_until timestamptz NULL,
  last_error text NULL,
  provider_message_id text NULL,
  created_at timestamptz NOT NULL,
  sent_at timestamptz NULL,
  completed_at timestamptz NULL,
  CONSTRAINT ck_ed_status CHECK (status IN ('Queued','Sending','RetryScheduled','Sent','Failed','Suppressed'))
);
CREATE INDEX ix_ed_due    ON app.email_deliveries (next_attempt_at) WHERE status IN ('Queued','RetryScheduled');
CREATE INDEX ix_ed_status ON app.email_deliveries (status, created_at DESC);
CREATE INDEX ix_ed_recipient ON app.email_deliveries (recipient_user_id, created_at DESC);

CREATE TABLE app.idempotency_keys (
  key text NOT NULL,
  user_id uuid NOT NULL,
  route text NOT NULL,
  response_status integer NOT NULL,
  response_body jsonb NULL,
  created_at timestamptz NOT NULL,
  PRIMARY KEY (user_id, route, key)
);
CREATE INDEX ix_idem_created ON app.idempotency_keys (created_at);
```

Notification categories: `TaskAssigned`, `TaskUnassigned`, `CommentAdded`, `Mention`, `ReminderDue`, `WorkspaceInvitation`, `MemberJoined`, `MemberRemoved`, `MemberRoleChanged`, `TaskCompleted`, `SecurityAlert`, `AccountNotice`. `SecurityAlert` and `WorkspaceInvitation` emails are mandatory and cannot be disabled.

## 5.9 Entity relationship summary

```text
asp_net_users 1──* user_sessions
asp_net_users 1──* workspace_members *──1 workspaces
workspaces    1──* workspace_invitations
workspaces    1──* workspace_audit_events (logical, no FK)
workspaces    1──* todo_items
todo_items    1──* subtasks
todo_items    1──* todo_assignees
todo_items    1──* todo_comments 1──* todo_comment_revisions
todo_items    1──* todo_watchers
todo_items    1──* todo_activities
todo_items    1──* reminders
todo_items    1──0..1 recurrence_rules 1──* scheduled_occurrences
todo_items    *──* tags via todo_tags
categories    1──* todo_items (SET NULL on delete)
asp_net_users 1──* notifications 1──* email_deliveries
```

## 5.10 Index and constraint rationale

| Guarantee | Mechanism |
| --- | --- |
| One active Owner per workspace | `ux_wm_one_owner` partial unique index + `Workspace.Create`/`TransferOwnership` entity methods. |
| One active membership per user/workspace | `ux_wm_active` partial unique index. |
| One pending invitation per email/workspace | `ux_wi_pending` partial unique index. |
| One live recurrence rule per template | `ux_rr_template` partial unique index. |
| No duplicate occurrence | `ux_todo_occurrence`; `scheduled_occurrences` primary key. |
| No duplicate active reminder | `ux_rem_dedupe` partial unique index. |
| No duplicate notification | `ux_notif_dedupe` unique constraint. |
| Completed todo has a timestamp | `ck_todo_completion` (R1) + entity method. |
| Personal/workspace scope never mixes | `ck_cat_scope`, `ck_tag_scope`, and API validation. |
| Category/tag names unique per scope, case-insensitively | `ux_categories_name`, `ux_tags_name` on `lower(name)` where not deleted. |
| Audit cannot be updated by app role | Grant only `INSERT`/`SELECT` on audit tables; no `UPDATE`/`DELETE`. |

## 5.11 Allow-listed `IgnoreQueryFilters()` uses

The soft-delete filter may be bypassed only in these slices, and AT-07 enforces the allow-list:

| Slice | Why |
| --- | --- |
| `RestoreTodo` | Must find a soft-deleted todo. |
| `GetTodos` with `state=deleted` | Owner/Admin retention view, within 30 days. |
| `RunRetentionCleanup` | Purges rows past retention. |
| `DeleteAccount` purge | Finds pending-deletion users. |
| `GetAuditHistory` / `GetWorkspaceAudit` | Audit tables have no soft-delete filter. |

# 6. Complete API Catalogue

All routes are under `/api/v1`. Unless marked **Anon**, every route requires an authenticated session (401 otherwise). **Every state-changing route (`POST`, `PUT`, `PATCH`, `DELETE`) that acts on an authenticated session requires antiforgery** (`X-XSRF-TOKEN`); missing or invalid token returns `400 antiforgery_invalid`. The `CSRF` column states the rule per group. Auth legend: **Self** = acting on own data; **WS:perm** = workspace permission (§4.4); **Todo:view/edit/delete** = `ITodoAccess`; **Admin** = global role; **Anon** = explicitly anonymous and rate-limited.

Pagination contract for every `GET` list: `page` ≥ 1 (default 1), `pageSize` 1–100 (default 25), `400 invalid_page_size` above 100. Responses use `{ items, page, pageSize, total, totalPages }`.

**Deferred routes:** rows marked `(DEF)` or `(DEF/R4)` document a reserved contract but are **not registered** in this implementation plan. They return `404` because the route does not exist, or `501 not_implemented` only if a flag-gated stub is explicitly registered. They must not appear in the generated OpenAPI document unless the feature flag is on. The current deferred set is passkeys, phone/SMS, duplicate todo, saved views and PDF export.

## 6.1 Identity and account routes

**Antiforgery:** every `POST`/`PUT`/`PATCH`/`DELETE` in this section requires it unless the row says **Anon**. Anonymous auth routes still require a valid antiforgery token where the endpoint is browser-initiated and the SPA has one; the explicit exception list in §0.4 applies.

| Slice | Route | Story | Auth | CSRF | Success | Key errors |
| --- | --- | --- | --- | --- | --- | --- |
| GetAntiforgeryToken | `GET /auth/antiforgery` | US-NFR-002 | Anon | — | 200 `{token}` | |
| RegisterUser | `POST /auth/register` (optional `invitationToken`) | US-IAM-001, US-IAM-004 | Anon, rate-limited | Anon | 201 `{userId}`; invitation context preserved | 400 `validation_failed`; 409 `email_already_registered`; 404 `invitation_not_found`; 410 `invitation_expired` |
| ConfirmEmail | `POST /auth/confirm-email` | US-IAM-002 | Anon | Anon | 204 (idempotent) | 400 `token_invalid`; 410 `token_expired` |
| ResendEmailConfirmation | `POST /auth/resend-confirmation` | US-IAM-003 | Anon, rate-limited | Anon | 202 always | 429 `rate_limited` |
| Login | `POST /auth/login` | US-IAM-005 | Anon, rate-limited | Anon | 200 `{status: Authenticated\|MfaRequired}` | 401 `invalid_credentials`; 403 `account_locked`, `email_not_confirmed`; 429 |
| VerifyMfa | `POST /auth/login/mfa` | US-IAM-012 | Partial login ticket | Anon | 200 `{status: Authenticated}` | 401 `invalid_code`; 429 |
| LoginWithRecoveryCode | `POST /auth/login/recovery-code` | US-IAM-013 | Partial login ticket | Anon | 200 | 401 `invalid_code`; 429 |
| Logout | `POST /auth/logout` | US-IAM-006 | Self | Yes | 204 | |
| RequestPasswordReset | `POST /auth/forgot-password` | US-IAM-008 | Anon, rate-limited | Anon | 202 always | 429 |
| ResetPassword | `POST /auth/reset-password` | US-IAM-009 | Anon | Anon | 204 | 400 `token_invalid`; 410 `token_expired` |
| ExternalLoginChallenge | `GET /auth/external/{provider}/challenge` | US-IAM-015 | Anon | — | 302 to provider | 400 `provider_unknown`; 503 `provider_unavailable` |
| ExternalLoginCallback | `GET /auth/external/{provider}/callback` | US-IAM-015 | Anon | — | 302 to SPA with one-time code | 400 `state_invalid`; 401 `external_login_failed` |
| PasskeyLoginOptions | `POST /auth/passkeys/options` | US-IAM-019 | Anon | Anon | 200 challenge | 404 `no_credential` (DEF) |
| PasskeyLogin | `POST /auth/passkeys/login` | US-IAM-019 | Anon | Anon | 200 `{status: Authenticated}` | 401 `invalid_assertion` (DEF) |
| GetCurrentUser | `GET /me` | US-IAM-007 | Self | — | 200 `CurrentUser` | 401 |
| GetProfile | `GET /me/profile` | US-IAM-021 | Self | — | 200 `Profile` | 401 |
| UpdateProfile | `PATCH /me/profile` | US-IAM-021 | Self | **Yes** | 200 `Profile` | 400 `validation_failed` |
| UpdatePreferences | `PATCH /me/preferences` | US-IAM-024 | Self | **Yes** | 200 `Preferences` | 400 `invalid_time_zone`, `invalid_locale` |
| ChangePassword | `PUT /me/password` | US-IAM-010 | Self (+ current password) | **Yes** | 204 | 400 `invalid_current_password` |
| ChangeEmail | `POST /me/email/change` | US-IAM-022 | Self (+ password) | **Yes** | 202 | 409 `email_already_registered`; 400 `invalid_password` |
| ConfirmEmailChange | `POST /me/email/confirm` | US-IAM-022 | Self | **Yes** | 204 | 400 `token_invalid`; 410 `token_expired` |
| AddPhone | `POST /me/phone` | US-IAM-023 | Self (+ password) | **Yes** | 202 | 400 `invalid_phone` (DEF/R4) |
| VerifyPhone | `POST /me/phone/verify` | US-IAM-023 | Self | **Yes** | 204 | 400 `invalid_code` (DEF/R4) |
| RemovePhone | `DELETE /me/phone` | US-IAM-023 | Self (+ password) | **Yes** | 204 | (DEF/R4) |
| SetupMfa | `POST /me/mfa/setup` | US-IAM-011 | Self (+ password) | **Yes** | 200 `{sharedKey, otpauthUri}` | 409 `mfa_already_enabled` |
| EnableMfa | `POST /me/mfa/enable` | US-IAM-011 | Self | **Yes** | 200 `{recoveryCodes}` | 400 `invalid_code` |
| GenerateRecoveryCodes | `POST /me/mfa/recovery-codes` | US-IAM-013 | Self (+ password) | **Yes** | 200 `{recoveryCodes}` | 400 `mfa_not_enabled` |
| DisableMfa | `DELETE /me/mfa` | US-IAM-014 | Self (+ password + code) | **Yes** | 204 | 400 `invalid_code`; 403 `mfa_required_for_role` |
| LinkExternal | `POST /me/external-logins/{provider}/link` | US-IAM-016 | Self | **Yes** | 204 | 409 `external_already_linked` |
| UnlinkExternal | `DELETE /me/external-logins/{provider}` | US-IAM-017 | Self (+ password) | **Yes** | 204 | 409 `last_login_method` |
| ListPasskeys | `GET /me/passkeys` | US-IAM-020 | Self | — | 200 list | (DEF/R4) |
| RegisterPasskeyOptions | `POST /me/passkeys/options` | US-IAM-018 | Self | **Yes** | 200 challenge | (DEF/R4) |
| RegisterPasskey | `POST /me/passkeys` | US-IAM-018 | Self | **Yes** | 201 | 400 `invalid_attestation` (DEF/R4) |
| RemovePasskey | `DELETE /me/passkeys/{id}` | US-IAM-020 | Self (+ password) | **Yes** | 204 | 404; 409 `last_login_method` (DEF/R4) |
| GetSessions | `GET /me/sessions` | US-IAM-026 | Self | — | 200 list | |
| RevokeSession | `DELETE /me/sessions/{id}` | US-IAM-027 | Self | **Yes** | 204 | 404 |
| RevokeOtherSessions | `DELETE /me/sessions` | US-IAM-028 | Self (+ password) | **Yes** | 204 | |
| DeleteAccount | `DELETE /me` | US-IAM-025 | Self (+ password) | **Yes** | 202 | 409 `owns_workspaces`; 400 `invalid_password` |
| CancelAccountDeletion | `POST /me/deletion/cancel` | US-IAM-025 | Self | **Yes** | 200 | 409 `not_pending_deletion` |

`GET /me` and `GET /me/profile` may be combined in the implementation; the contract keeps both for frontend clarity. `GetCurrentUser` never returns hashes, stamps, tokens, recovery codes or secrets.

## 6.2 Administration and audit routes

**Antiforgery:** every `POST`/`PUT`/`PATCH`/`DELETE` requires it. Reads do not.

| Slice | Route | Story | Auth | Success | Key errors |
| --- | --- | --- | --- | --- | --- |
| SearchUsers | `GET /admin/users?q=&status=&role=&page=&pageSize=` | US-ADM-001 | Support/Platform Admin | 200 paged | 400 `invalid_filter` |
| GetUserDetails | `GET /admin/users/{id}` | US-ADM-001 | Support/Platform Admin | 200 `AdminUser` | 404 |
| DisableUser | `POST /admin/users/{id}/disable` | US-ADM-002 | Platform Admin + MFA | 204 | 409 `admin_guard`; 400 `reason_required` |
| ReactivateUser | `POST /admin/users/{id}/reactivate` | US-ADM-003 | Platform Admin + MFA | 204 | 409 `admin_guard` |
| AssignGlobalRole | `PUT /admin/users/{id}/roles` | US-ADM-004 | Platform Admin + MFA | 204 | 409 `admin_guard`, `privilege_escalation` |
| GetAuditHistory | `GET /admin/audit-events?type=&actorUserId=&subjectUserId=&from=&to=&page=&pageSize=` | US-AUD-002 | Support/Platform Admin | 200 paged | 400 `invalid_range` |
| GetEmailDeliveries | `GET /admin/email-deliveries?status=&templateKey=&from=&to=&page=&pageSize=` | US-NOT-006 | Support/Platform Admin | 200 paged | 400 |

Admin writes are audited with `actor`, `subject`, `before`, `after` (roles/status only; no secrets). `DisableUser` revokes all sessions and bumps the security stamp in the same transaction.

## 6.3 Todo routes

**Antiforgery:** every `POST`/`PUT`/`PATCH`/`DELETE` requires it. `GET` does not.

| Slice | Route | Story | Auth | Success | Key errors |
| --- | --- | --- | --- | --- | --- |
| CreateTodo | `POST /todos` | US-TODO-001 | Self; workspace: `WS:TodoCreate` | 201 `Todo` | 400; 403; 404; 409 `workspace_archived` |
| GetTodos | `GET /todos` | US-TODO-002/010/011/012 | `VisibleTo` | 200 paged | 400 `invalid_sort_field`, `invalid_page_size`; 404 unknown workspace |
| GetTodo | `GET /todos/{id}` | US-TODO-003 | Todo:view | 200 `Todo` + ETag | 404 |
| UpdateTodo | `PATCH /todos/{id}` + `If-Match` | US-TODO-004 | Todo:edit | 200 `Todo` | 409 `concurrency_conflict`, `invalid_state_transition`, `todo_archived`; 400 `use_complete_endpoint`, `workspace_immutable` |
| CompleteTodo | `POST /todos/{id}/complete` | US-TODO-005 | Todo:edit | 200 (idempotent) | 404; 403 |
| ReopenTodo | `POST /todos/{id}/reopen` | US-TODO-006 | Todo:edit | 200 (idempotent) | 404; 403 |
| DeleteTodo | `DELETE /todos/{id}` | US-TODO-007 | Todo:delete | 204 (idempotent) | 404 |
| RestoreTodo | `POST /todos/{id}/restore` | US-TODO-008 | Todo:delete | 200 | 409 `not_deleted`; 410 `retention_expired` |
| ArchiveTodo | `POST /todos/{id}/archive` | US-TODO-009 | Todo:edit | 200 (idempotent) | 404 |
| UnarchiveTodo | `POST /todos/{id}/unarchive` | US-TODO-009 | Todo:edit | 200 (idempotent) | 404 |
| CreateSubtask | `POST /todos/{id}/subtasks` | US-TODO-013 | Todo:edit | 201 `Subtask` | 409 `too_many_subtasks` |
| UpdateSubtask | `PATCH /todos/{id}/subtasks/{sid}` | US-TODO-014 | Todo:edit | 200 | 404; 409 `concurrency_conflict` |
| DeleteSubtask | `DELETE /todos/{id}/subtasks/{sid}` | US-TODO-014 | Todo:edit | 204 | 404 |
| ReorderSubtasks | `PUT /todos/{id}/subtasks/order` | US-TODO-015 | Todo:edit | 204 | 400 `ids_mismatch`; 409 `concurrency_conflict` |
| BulkUpdateTodos | `POST /todos/bulk` | FR-TODO-010 | `VisibleTo` per id; edit per id | 200 `{updated, skipped}` | 400 `too_many_ids`, `mixed_scope`; 404 if any id is hidden (§10.2.8) |
| DuplicateTodo | `POST /todos/{id}/duplicate` | FR-TODO-009 | Todo:view + create in same scope | 201 | (DEF) |
| GetSavedViews / CreateSavedView / DeleteSavedView | `GET/POST/DELETE /me/saved-views[/{id}]` | FR-TODO-048 | Self | 200/201/204 | (DEF) |

`GetTodos` query parameters: `scope` (`personal` default or `workspace`), `workspaceId`, `state` (`active` default, `archived`, `deleted`), `status[]`, `priority[]`, `dueFrom`, `dueTo`, `overdue`, `categoryId`, `tagId[]`, `tagMode` (`any` or `all`), `assignedToMe`, `q`, `page`, `pageSize`, `sort` (`dueAt`, `createdAt`, `updatedAt`, `priority`, `title`, `status`), `direction` (`asc`/`desc`). AND between filters, OR within a multi-value filter. `scope=deleted` is only valid for personal (own) or workspace Owner/Admin within retention.

## 6.4 Workspace routes

**Antiforgery:** every `POST`/`PATCH`/`DELETE` requires it. `GET` does not.

| Slice | Route | Story | Auth | Success | Key errors |
| --- | --- | --- | --- | --- | --- |
| CreateWorkspace | `POST /workspaces` | US-WS-001 | Self | 201 `Workspace` | 409 `workspace_limit_reached` |
| GetMyWorkspaces | `GET /workspaces` | US-WS-002 | Self | 200 paged | |
| GetWorkspace | `GET /workspaces/{id}` | US-WS-002/003 | member | 200 `Workspace` + ETag | 404 |
| CheckWorkspaceAccess | `GET /workspaces/{id}/me` | US-MEM-010 | member | 200 `{role, permissions[]}` | 404 |
| UpdateWorkspace | `PATCH /workspaces/{id}` + `If-Match` | US-WS-003 | WS:WorkspaceUpdate | 200 | 409 `concurrency_conflict`; 404 |
| ArchiveWorkspace | `POST /workspaces/{id}/archive` | US-WS-004 | Owner | 200 (idempotent) | 404 |
| DeleteWorkspace | `DELETE /workspaces/{id}` `{confirmName}` | US-WS-005 | Owner | 204 | 400 `confirmation_mismatch`; 404 |
| TransferOwnership | `POST /workspaces/{id}/transfer-ownership` | US-WS-006 | Owner | 200 | 409 `target_not_active_member`, `same_owner` |
| GetWorkspaceMembers | `GET /workspaces/{id}/members` | US-MEM-006 | WS:MembersView | 200 paged | 404 |
| ChangeMemberRole | `PATCH /workspaces/{id}/members/{userId}` | US-MEM-007 | WS:MembersManage | 200 | 409 `final_owner`, `admin_guard`, `concurrency_conflict`; 404 |
| RemoveMember | `DELETE /workspaces/{id}/members/{userId}` | US-MEM-008 | WS:MembersManage | 204 | 409 `final_owner`, `admin_guard`; 404 |
| LeaveWorkspace | `POST /workspaces/{id}/leave` | US-MEM-009 | member | 204 | 409 `owner_must_transfer`; 404 |
| InviteMember | `POST /workspaces/{id}/invitations` | US-MEM-001 | WS:MembersInvite | 201 `Invitation` | 409 `invitation_already_pending`, `duplicate_membership`; 400 `invalid_role`; 429 |
| GetInvitations | `GET /workspaces/{id}/invitations` | US-MEM-004 | WS:MembersInvite | 200 paged | 404 |
| CancelInvitation | `DELETE /workspaces/{id}/invitations/{invId}` | US-MEM-004 | WS:MembersInvite | 204 | 409 `not_pending`; 404 |
| ResendInvitation | `POST /workspaces/{id}/invitations/{invId}/resend` | US-MEM-005 | WS:MembersInvite | 202 | 409 `not_pending`, `invitation_expired`; 429 |
| GetMyInvitations | `GET /me/invitations` | derived | Self | 200 | |
| PreviewInvitation | `POST /invitations/preview` `{token}` | US-IAM-004 | Anon | 200 `{workspaceName, role, emailMasked}` | 404 `invitation_not_found`; 410 `invitation_expired` |
| AcceptInvitation | `POST /invitations/accept` `{token}` | US-MEM-002 | Self (email must match) | 200 `{workspaceId}` | 403 `email_mismatch`, `email_not_confirmed`; 404; 410 `invitation_expired`, `invitation_unavailable` |
| RejectInvitation | `POST /invitations/reject` `{token}` | US-MEM-003 | Self (email must match) | 204 | 403 `email_mismatch`; 404; 410 |
| GetWorkspaceAudit | `GET /workspaces/{id}/audit-events` | FR-AUD-004 | Owner/Admin | 200 paged | 404 |

Tokens are sent in request bodies, never in URL paths. The email link is `https://app/invitations/accept#token=...` (fragment) and the SPA posts it.

## 6.5 Collaboration routes

**Antiforgery:** every `POST`/`PUT`/`DELETE` requires it. `GET` does not.

| Slice | Route | Story | Auth | Success | Key errors |
| --- | --- | --- | --- | --- | --- |
| AssignTodo | `POST /todos/{id}/assignees` `{userId}` | US-COL-001 | WS:TodoAssign | 201 | 409 `assignee_not_member`, `already_assigned`, `too_many_assignees`; 400 `personal_todo_not_assignable`; 404 |
| RemoveAssignee | `DELETE /todos/{id}/assignees/{userId}` | US-COL-002 | WS:TodoAssign | 204 (idempotent) | 404 |
| GetAssignedTodos | `GET /me/assigned-todos` | US-COL-003 | Self | 200 paged | |
| AddComment | `POST /todos/{id}/comments` `{body, mentionedUserIds?}` | US-COL-004/008 | WS:CommentCreate | 201 `Comment` | 400 `invalid_mention`; 404 |
| GetComments | `GET /todos/{id}/comments` | US-COL-004 | Todo:view | 200 paged | 404 |
| UpdateComment | `PATCH /todos/{id}/comments/{cid}` | US-COL-005 | author or WS:CommentModerate | 200 `Comment` | 403; 404 |
| DeleteComment | `DELETE /todos/{id}/comments/{cid}` | US-COL-006 | author or WS:CommentModerate | 204 | 403; 404 |
| GetTodoActivity | `GET /todos/{id}/activity` | US-COL-007 | Todo:view | 200 paged | 404 |
| WatchTodo | `PUT /todos/{id}/watch` | US-COL-009 | Todo:view | 204 (idempotent) | 404 |
| UnwatchTodo | `DELETE /todos/{id}/watch` | US-COL-009 | Todo:view | 204 (idempotent) | 404 |

Mentions are stored in `todo_comments.mentioned_user_ids`; there is no separate mention route. `GetAssignedTodos` supports the same filters as `GetTodos` minus `scope`.

## 6.6 Organization routes

**Antiforgery:** every `POST`/`PATCH`/`DELETE` requires it. `GET` does not.

| Slice | Route | Story | Auth | Success | Key errors |
| --- | --- | --- | --- | --- | --- |
| CreateCategory | `POST /categories` `{name, workspaceId?, color?}` | US-ORG-001 | Self or WS:OrganizationManage | 201 | 409 `duplicate_name`, `category_limit_reached`; 404 |
| GetCategories | `GET /categories?workspaceId=` | US-ORG-001 | Self or WS:MembersView | 200 paged | 404 |
| UpdateCategory | `PATCH /categories/{id}` + `If-Match` | US-ORG-002 | owner or WS:OrganizationManage | 200 | 400 `scope_immutable`; 409 `duplicate_name`, `concurrency_conflict` |
| DeleteCategory | `DELETE /categories/{id}` | US-ORG-003 | owner or WS:OrganizationManage | 204 (idempotent) | 404 |
| CreateTag | `POST /tags` `{name, workspaceId?, color?}` | US-ORG-004 | Self or WS:OrganizationManage | 201 | 409 `duplicate_name`, `tag_limit_reached`; 404 |
| GetTags | `GET /tags?workspaceId=` | US-ORG-004 | Self or WS:MembersView | 200 paged | 404 |
| UpdateTag | `PATCH /tags/{id}` + `If-Match` | US-ORG-005 | owner or WS:OrganizationManage | 200 | 400 `scope_immutable`; 409 |
| DeleteTag | `DELETE /tags/{id}` | US-ORG-006 | owner or WS:OrganizationManage | 204 | 404 |
| AssignTag | `PUT /todos/{id}/tags/{tagId}` | US-ORG-005 | Todo:edit | 204 (idempotent) | 409 `tag_scope_mismatch`, `too_many_tags`; 404 |
| RemoveTag | `DELETE /todos/{id}/tags/{tagId}` | US-ORG-005 | Todo:edit | 204 (idempotent) | 404 |

## 6.7 Scheduling routes

**Antiforgery:** every `POST`/`PATCH`/`DELETE` requires it. `GET` does not.

| Slice | Route | Story | Auth | Success | Key errors |
| --- | --- | --- | --- | --- | --- |
| CreateRecurrence | `POST /todos/{id}/recurrence` | US-SCH-001 | Todo:edit | 201 `Recurrence` | 409 `recurrence_exists`; 400 `invalid_recurrence`, `invalid_time_zone`; 404 |
| GetRecurrence | `GET /todos/{id}/recurrence` | US-SCH-001 | Todo:view | 200 | 404 `recurrence_not_found` |
| UpdateRecurrence | `PATCH /todos/{id}/recurrence` + `If-Match` | US-SCH-003 | Todo:edit | 200 | 409 `concurrency_conflict`; 400; 404 |
| StopRecurrence | `POST /todos/{id}/recurrence/stop` `{mode: Pause\|End}` | US-SCH-004 | Todo:edit | 204 (idempotent) | 404 |
| CreateReminder | `POST /todos/{id}/reminders` | US-SCH-005 | Todo:view (+ assign rules) | 201 `Reminder` | 400 `reminder_in_past`, `invalid_reminder`; 409 `reminder_exists`, `too_many_reminders`; 404 |
| GetReminders | `GET /todos/{id}/reminders` | US-SCH-005 | Todo:view | 200 paged | 404 |
| UpdateReminder | `PATCH /todos/{id}/reminders/{rid}` | US-SCH-006 | creator or Todo:edit | 200 | 400; 409 `reminder_not_scheduled`; 404 |
| DeleteReminder | `DELETE /todos/{id}/reminders/{rid}` | US-SCH-007 | creator or Todo:edit | 204 (idempotent) | 404 |

## 6.8 Notification routes

**Antiforgery:** every `POST`/`PUT` requires it. `GET` does not.

| Slice | Route | Story | Auth | Success | Key errors |
| --- | --- | --- | --- | --- | --- |
| GetNotifications | `GET /notifications?unreadOnly=&page=&pageSize=` | US-NOT-002 | Self | 200 paged | |
| GetUnreadCount | `GET /notifications/unread-count` | US-NOT-004 | Self | 200 `{count}` | |
| MarkAsRead | `POST /notifications/{id}/read` | US-NOT-003 | Self (others' ids: 404) | 204 (idempotent) | 404 |
| MarkAllAsRead | `POST /notifications/read-all` | US-NOT-003 | Self | 204 | |
| GetPreferences | `GET /notifications/preferences` | US-NOT-004 | Self | 200 list | |
| UpdatePreferences | `PUT /notifications/preferences` | US-NOT-004 | Self | 204 | 400 `mandatory_notification`, `unknown_category` |

## 6.9 Reporting routes

**Antiforgery:** reporting routes are read-only `GET`, so no antiforgery. Export is `GET` and streams; it must still be authorized and rate-limited.

| Slice | Route | Story | Auth | Success | Key errors |
| --- | --- | --- | --- | --- | --- |
| GetPersonalDashboard | `GET /dashboard?scope=personal\|all&workspaceId=` | US-REP-001 | Self | 200 | 404 unknown workspace |
| GetProductivityTrends | `GET /dashboard/trends?from=&to=&bucket=day\|week&scope=` | US-REP-002 | Self | 200 | 400 `range_too_large`, `invalid_range` |
| GetWorkspaceDashboard | `GET /workspaces/{id}/dashboard` | US-REP-003 | WS:ReportsView | 200 | 404 |
| GetMemberSummary | `GET /workspaces/{id}/reports/member-summary?from=&to=` | US-REP-004 | WS:ReportsMembers | 200 | 404 |
| ExportTasks | `GET /reports/todos.csv?...filters...` | US-REP-005 | Self; workspace: WS:ReportsExport | 200 `text/csv` | 413 `export_too_large`; 404 |
| ExportTasksPdf | `GET /reports/todos.pdf?...filters...` | FR-REP-009 | same as CSV | 200 `application/pdf` | 413; 501 if disabled (DEF/R4) |

CSV columns: `Id, Title, Description, Status, Priority, DueAt, CompletedAt, CreatedAt, Workspace, Category, Tags, Assignees`. CSV is UTF-8 with BOM, RFC 4180, and cells beginning with `=`, `+`, `-`, `@`, tab or CR are prefixed with `'` to prevent injection.

## 6.10 Platform and health routes

| Route | Auth | Purpose |
| --- | --- | --- |
| `GET /health/live` | Anon | Process liveness; no database dependency. |
| `GET /health/ready` | Anon (or infrastructure-only) | Database and required configuration readiness. |
| `GET /api/v1/health` | Anon | Optional version/build metadata; no secrets. |

There are no other platform routes in this increment. Outbox dispatch routes do not exist (X-01).

## 6.11 Route count and coverage rule

The catalogue above is the complete API surface for the remaining scope. A slice is not complete unless:

1. its route is present here or added by an approved change;
2. its story/FR is in Appendix D with a status;
3. its authorization row is in §8;
4. its test rows are in §12;
5. its OpenAPI metadata declares every status in the error table.

# 7. Request/Response Schemas and Validation Limits

## 7.1 Global rules

- JSON is camelCase. Timestamps are ISO 8601 UTC with `Z`. Date-only values use `yyyy-MM-dd`. Local recurrence values use `yyyy-MM-ddTHH:mm:ss` with no offset plus `timeZoneId`.
- Nullable fields are present as `null`, not omitted, in responses. Requests use JSON merge-patch for `PATCH` where stated; omitted means unchanged, `null` means clear only for nullable fields.
- Identity fields (`ownerUserId`, `authorUserId`, `actorUserId`, `recipientUserId` where self) are **never** accepted from the request body. They come from `ICurrentUser` or from a validated path/member check.
- Client-supplied `id` and `version` are not accepted on create; `version` is exchanged only through `If-Match`.
- Every string is trimmed before validation unless stated. Unicode normalization is NFC for names and NFKC for emails.
- Validation errors use `400 validation_failed` with `errors: { field: [messages] }`. A single semantic error uses a stable `code`.

## 7.2 Identity schemas

```json
// RegisterRequest (invitationToken optional; when present, the email must match the invitation)
{ "email": "an@example.com", "password": "correct horse battery", "displayName": "An Nguyen", "timeZoneId": "Asia/Ho_Chi_Minh", "locale": "en", "invitationToken": null }

// LoginRequest
{ "email": "an@example.com", "password": "...", "rememberMe": true }

// MfaVerifyRequest
{ "code": "123456", "rememberBrowser": false }

// SetupMfaResponse
{ "sharedKey": "BASE32...", "otpauthUri": "otpauth://totp/..." }

// EnableMfaResponse
{ "recoveryCodes": ["ABCDE-12345", "..."] }

// ChangePasswordRequest
{ "currentPassword": "...", "newPassword": "...", "confirmPassword": "..." }

// ChangeEmailRequest
{ "newEmail": "new@example.com", "password": "..." }

// DeleteAccountRequest (DELETE /me body; confirmation must equal the current email)
{ "password": "...", "confirmEmail": "an@example.com" }

// RevokeOtherSessionsRequest (DELETE /me/sessions body)
{ "password": "...", "includeCurrent": false }

// UpdateProfileRequest (merge-patch; displayName/avatarUrl/locale/timeZoneId)
{ "displayName": "An Nguyen", "avatarUrl": null, "locale": "vi", "timeZoneId": "Asia/Ho_Chi_Minh" }

// CurrentUser / Profile
{ "id": "...", "email": "an@example.com", "displayName": "An Nguyen", "avatarUrl": null,
  "emailConfirmed": true, "phoneNumber": null, "phoneNumberConfirmed": false,
  "timeZoneId": "Asia/Ho_Chi_Minh", "locale": "vi", "globalRoles": ["StandardUser"],
  "mfaEnabled": false, "hasPassword": true, "externalLogins": ["Google"], "status": "Active" }

// Session
{ "id": "...", "createdAt": "...", "lastSeenAt": "...", "expiresAt": "...",
  "ipAddress": "203.0.113.10", "userAgent": "Firefox/...", "isCurrent": true, "isPersistent": true }

// AdminUser (never includes hashes, stamps, tokens)
{ "id": "...", "email": "...", "displayName": "...", "status": "Active", "emailConfirmed": true,
  "globalRoles": ["StandardUser"], "mfaEnabled": true, "createdAt": "...", "lastLoginAt": "...",
  "disabledAt": null, "disabledReason": null }
```

| Field | Rule |
| --- | --- |
| `email` | RFC 5322 practical check; ≤ 254; normalized NFKC + trim + lower. |
| `password` | Length 12–128; no leading/trailing whitespace change; Identity policy plus breached-password check if configured. |
| `displayName` | 1–100 after trim; may be empty only for legacy rows, not on update. |
| `avatarUrl` | ≤ 500; `https` only; no `javascript:`/`data:`; may be `null`. |
| `timeZoneId` | Must resolve in NodaTime TZDB; `400 invalid_time_zone`. |
| `locale` | Allow-list `en`, `vi` (extend with configuration); `400 invalid_locale`. |
| `reason` (disable) | 1–500; required for `DisableUser`; stored in `disabled_reason`; audit stores it. |
| `roles` | Subset of `StandardUser`, `SupportAdministrator`, `PlatformAdministrator`; `StandardUser` always retained. |
| `invitationToken` | Optional; 43–86 base64url characters. If present, the invitation must be `Pending`, not expired, and its normalized email must equal the registration email. Registration does not create membership; `POST /invitations/accept` does, after email confirmation. |

## 7.3 Todo schemas

```json
// Todo
{ "id": "...", "title": "Complete project proposal", "description": null,
  "status": "Pending", "priority": "Medium", "dueAt": "2026-12-10T10:00:00Z",
  "completedAt": null, "completedByUserId": null,
  "ownerUserId": "...", "workspaceId": null, "categoryId": null,
  "tags": [{ "id": "...", "name": "urgent", "color": "#FF0000" }],
  "subtasks": [{ "id": "...", "title": "Draft outline", "isCompleted": false, "sortOrder": 1024 }],
  "subtaskProgress": { "completed": 0, "total": 1 },
  "assignees": [{ "userId": "...", "displayName": "Bao" }],
  "isArchived": false, "isDeleted": false,
  "recurrence": { "id": "...", "frequency": "Weekly", "status": "Active" },
  "createdAt": "...", "updatedAt": "...",
  "permissions": { "canEdit": true, "canDelete": true, "canAssign": false, "canComment": true } }

// CreateTodoRequest
{ "title": "Complete project proposal", "description": "Prepare initial proposal",
  "priority": "Medium", "dueAt": "2026-12-10T10:00:00Z", "workspaceId": null, "categoryId": null }

// UpdateTodoRequest (merge-patch; status only Pending<->InProgress)
{ "title": "New title", "description": null, "priority": "High",
  "dueAt": null, "categoryId": null, "status": "InProgress" }

// SubtaskRequest / UpdateSubtaskRequest
{ "title": "Draft outline" }
{ "title": "Draft outline v2", "isCompleted": true }

// ReorderSubtasksRequest
{ "ids": ["...", "..."], "version": 42 }

// BulkUpdateRequest
{ "ids": ["..."], "patch": { "priority": "High", "dueAt": "...", "status": "InProgress" } }
```

| Field | Rule |
| --- | --- |
| `title` | 1–200 after trim; required. |
| `description` | ≤ 10,000; nullable. |
| `priority` | `Low`, `Medium`, `High`, `Urgent`. |
| `status` (create/update) | Create defaults to `Pending`; update may set only `Pending` or `InProgress`; completion uses the complete route. |
| `dueAt` | ISO UTC; may be `null`; may be in the past (allowed; overdue is a computed state). |
| `workspaceId` | Must reference an Active workspace where the caller is a member with `TodoCreate`; immutable after create. |
| `categoryId` | Must be in the same scope as the todo (personal or the same workspace). |
| `ids` (bulk/reorder) | 1–100; distinct; all must belong to the caller-visible set. |
| `subtask.title` | 1–200; max 100 subtasks. |
| `sortOrder` | Server-derived `1024 * position`; clients never send it directly. |

## 7.4 Workspace schemas

```json
// Workspace
{ "id": "...", "name": "Product Team", "description": null, "status": "Active",
  "myRole": "Owner", "memberCount": 4, "createdAt": "...", "updatedAt": "..." }

// CreateWorkspaceRequest / UpdateWorkspaceRequest
{ "name": "Product Team", "description": "..." }

// DeleteWorkspaceRequest
{ "confirmName": "Product Team" }

// WorkspaceMember
{ "userId": "...", "displayName": "An Nguyen", "avatarUrl": null, "role": "Member",
  "joinedAt": "...", "email": "an@example.com" }

// InviteMemberRequest
{ "email": "bao@example.com", "role": "Member" }

// WorkspaceInvitation
{ "id": "...", "email": "bao@example.com", "role": "Member", "status": "Pending",
  "expiresAt": "...", "createdAt": "..." }

// TransferOwnershipRequest
{ "targetUserId": "..." }

// ChangeMemberRoleRequest
{ "role": "Admin" }
```

| Field | Rule |
| --- | --- |
| `name` | 1–100 after trim; duplicate names allowed (TD-V2-09). |
| `description` | ≤ 1,000; nullable. |
| `email` (invite) | ≤ 254; normalized; active member → `409 duplicate_membership`; pending → `409 invitation_already_pending`. |
| `role` (invite) | `Admin`, `Member`, `Guest`; `Owner` → `400 invalid_role`. An Admin may invite only `Member`/`Guest`. |
| `role` (change) | `Admin`, `Member`, `Guest`; target cannot be the Owner; Admin cannot change Admin. |
| `confirmName` | Exact match after trim; otherwise `400 confirmation_mismatch`. |
| `targetUserId` | Active Admin/Member; Guest → `409 target_not_active_member`. |
| `email` visibility | Full email only for Owner/Admin; Members see display name and avatar. |

## 7.5 Collaboration schemas

```json
// Comment
{ "id": "...", "todoId": "...", "author": { "id": "...", "displayName": "An" },
  "body": "Please review", "mentions": ["<userId>"], "createdAt": "...", "editedAt": null }

// AddCommentRequest
{ "body": "Please review @Bao", "mentionedUserIds": ["..."] }

// UpdateCommentRequest
{ "body": "Updated text", "mentionedUserIds": ["..."] }

// AssignTodoRequest
{ "userId": "..." }

// Activity
{ "id": "...", "type": "TodoCompleted", "actor": { "id": "...", "displayName": "An" },
  "data": { "from": "Pending", "to": "Completed" }, "occurredAt": "..." }
```

| Field | Rule |
| --- | --- |
| `body` | 1–5,000 after trim; required. |
| `mentionedUserIds` | ≤ 20; distinct; each an active workspace member who can view the todo; Guest must be assigned; otherwise `400 invalid_mention`. |
| `userId` (assign) | Active workspace member; max 10 active assignees; duplicate → `409 already_assigned`. |
| `data` (activity) | Allow-listed keys; no comment bodies or email addresses. |

## 7.6 Organization schemas

```json
// Category / Tag
{ "id": "...", "name": "Work", "scope": "Workspace", "workspaceId": "...",
  "color": "#3366FF", "createdAt": "...", "updatedAt": "..." }

// CreateCategoryRequest / CreateTagRequest
{ "name": "Work", "workspaceId": null, "color": "#3366FF" }

// UpdateCategoryRequest / UpdateTagRequest (merge-patch; scope is immutable)
{ "name": "Deep Work", "color": null }
```

| Field | Rule |
| --- | --- |
| `name` | 1–50 after trim; case-insensitive unique per scope. |
| `scope` | Derived from `workspaceId`; never accepted as a free string; immutable. |
| `workspaceId` | `null` = Personal; present = Workspace with `OrganizationManage`. |
| `color` | `#RRGGBB` or `null`; lowercase/uppercase both accepted, stored as sent after validation. |
| Limits | 100 categories and 200 tags per scope. |

## 7.7 Scheduling schemas

```json
// Recurrence
{ "id": "...", "frequency": "Weekly", "interval": 1, "byWeekdays": [1, 3],
  "byMonthDay": null, "startLocal": "2026-12-01T09:00:00",
  "timeZoneId": "Asia/Ho_Chi_Minh", "endsOn": null, "maxOccurrences": null,
  "generationPolicy": "OnSchedule", "status": "Active",
  "nextOccurrenceAt": "...", "occurrencesGenerated": 0 }

// CreateRecurrenceRequest
{ "frequency": "Weekly", "interval": 1, "byWeekdays": [1, 3],
  "startLocal": "2026-12-01T09:00:00", "timeZoneId": "Asia/Ho_Chi_Minh",
  "endsOn": null, "maxOccurrences": 10, "generationPolicy": "OnSchedule" }

// Reminder
{ "id": "...", "recipientUserId": "...", "kind": "BeforeDue",
  "offsetMinutes": 60, "remindAt": "...", "status": "Scheduled" }

// CreateReminderRequest
{ "kind": "BeforeDue", "offsetMinutes": 60, "recipientUserId": null }

// CreateAbsoluteReminderRequest
{ "kind": "Absolute", "remindAt": "2026-12-10T09:00:00Z", "recipientUserId": null }
```

| Field | Rule |
| --- | --- |
| `frequency` | `Daily`, `Weekly`, `Monthly`, `Yearly`. |
| `interval` | 1–365. |
| `byWeekdays` | Required for Weekly; 1–7 ISO; sorted/deduped server-side. |
| `byMonthDay` | 1–31 or `-1`; only Monthly; day beyond month length clamps to last day. |
| `startLocal` | Local date/time, no offset; must be valid in `timeZoneId`. |
| `timeZoneId` | TZDB ID; `400 invalid_time_zone`. |
| `endsOn` / `maxOccurrences` | Mutually exclusive; one of them or neither. |
| `generationPolicy` | `OnSchedule` or `AfterCompletion`. |
| `kind` | `Absolute` or `BeforeDue`. |
| `offsetMinutes` | 1–40,320 (28 days) for `BeforeDue`; requires a due date. |
| `remindAt` | Must be in the future at create/update; past → `400 reminder_in_past`. |
| `recipientUserId` | `null` means caller; another user requires `TodoAssign` and an active assignment. |
| Limits | 10 active reminders per recipient per todo. |

## 7.8 Notification and reporting schemas

```json
// Notification
{ "id": "...", "category": "TaskAssigned", "title": "You were assigned a task",
  "body": "“Complete proposal” was assigned to you", "linkPath": "/todos/...",
  "isRead": false, "createdAt": "..." }

// Preferences (one row per category; defaults merged)
[{ "category": "TaskAssigned", "inAppEnabled": true, "emailEnabled": true, "mandatory": false }]

// Dashboard
{ "scope": "personal", "asOf": "...", "timeZoneId": "Asia/Ho_Chi_Minh",
  "totals": { "total": 42, "completed": 18, "pending": 20, "overdue": 4 },
  "dueToday": 3, "completedThisWeek": 7 }

// Trends
{ "from": "2026-11-01", "to": "2026-12-01", "bucket": "day",
  "points": [{ "date": "2026-11-01", "completed": 2, "created": 3 }] }

// Member summary
{ "workspaceId": "...", "from": "...", "to": "...",
  "members": [{ "userId": "...", "displayName": "An", "assigned": 10, "completed": 7, "overdue": 2 }] }
```

| Field | Rule |
| --- | --- |
| `category` | One of §5.8 categories; unknown → `400 unknown_category`. |
| `mandatory` | `SecurityAlert`, `WorkspaceInvitation` always true; disabling → `400 mandatory_notification`. |
| `from`/`to` | ISO date; `from <= to`; span ≤ 366 days; `400 invalid_range`/`range_too_large`. |
| `bucket` | `day` or `week`; response fills empty buckets with zero. |
| `scope` | `personal` (default) or `all` (personal + assigned workspace). Workspace reports are separate routes. |
| Export filters | The same filters as `GetTodos`; `413 export_too_large` above 50,000 rows. |

## 7.9 Admin schemas

```json
// Search filter
GET /admin/users?q=an&status=Active&role=StandardUser&page=1&pageSize=25

// AssignGlobalRoleRequest
{ "roles": ["StandardUser", "SupportAdministrator"] }

// DisableUserRequest
{ "reason": "Abuse report 2026-12-02" }

// SecurityAuditEvent
{ "id": "...", "occurredAt": "...", "eventType": "LoginFailed",
  "actorUserId": null, "subjectUserId": "...", "correlationId": "...",
  "data": { "reason": "invalid_credentials" } }
```

| Field | Rule |
| --- | --- |
| `q` | 1–100; searches normalized email and display name; `ILIKE` with escaped wildcards. |
| `status` | `Active`, `Disabled`, `PendingDeletion`. |
| `role` | One of the three global role names. |
| `roles` | Distinct subset; `StandardUser` must remain; cannot remove the last PlatformAdministrator. |
| `reason` | 1–500; stored and audited; never shown to the target user verbatim. |

# 8. Authorization Matrix and Hidden-Resource Behaviour

## 8.1 Decision model

Every authorization check returns one of three values:

| Decision | Meaning | HTTP mapping |
| --- | --- | --- |
| `Allowed` | Caller may perform the operation. | Proceed. |
| `Hidden` | Caller must not know the resource exists. | `404` (or the module's 404 code). |
| `Denied` | Caller can see the resource but lacks the operation permission. | `403 permission_denied`. |

Rules:

1. Evaluate **existence/visibility first**, then permission. A non-member, a deleted resource, or another user's private todo yields `Hidden`, never `403`.
2. Global platform roles are **never** consulted for workspace data. A PlatformAdministrator who is not a workspace member gets `404` on that workspace.
3. For list/search/export/dashboard queries, authorization is applied as a query filter (`VisibleTo` or explicit membership) before any user filter. A missing base filter is a release blocker.
4. A resource returning `Denied` may expose its existence only when the caller can already see it through another allowed route (for example a Member viewing a workspace todo but lacking `TodoDelete`).
5. Role changes and removals take effect on the next request because membership is read live; there is no cached membership across requests.

## 8.2 Identity and self routes

| Route group | Rule |
| --- | --- |
| `GET /me`, `PATCH /me/*`, `PUT /me/password`, `DELETE /me` | Self only; `UserId` from the session; 401 if unauthenticated. A user can never address another user's profile. |
| `POST /me/email/change`, `POST /me/email/confirm` | Self; current password required for the change; the token is bound to the user and the pending email. |
| `POST /me/mfa/*`, `DELETE /me/mfa` | Self; password and/or a valid MFA code required as stated in §6.1. Disabling MFA for a role that requires it returns `403 mfa_required_for_role`. |
| `GET/POST/DELETE /me/sessions*` | Self; session `id` must belong to the caller; another session id returns `404`. Revoking the current session ends access on the next request. |
| `POST /auth/*` (Anon) | Anonymous; rate-limited; generic responses for unknown emails. |
| `POST /auth/login/mfa`, `/auth/login/recovery-code` | Partial login ticket only; cannot call any other protected route until completed. |
| `GET /auth/external/*` | Anonymous; state/correlation validated; callback cannot be replayed. |
| Passkey routes (DEF) | Self for registration/management; anonymous for login; challenge single-use. |

## 8.3 Workspace role-permission matrix

`Y` = allowed, `-` = denied, `own` = only records the user created, `asg` = only todos assigned to the user.

| Permission | Owner | Admin | Member | Guest |
| --- | --- | --- | --- | --- |
| `WorkspaceUpdate` | Y | Y | - | - |
| `WorkspaceArchive` | Y | - | - | - |
| `WorkspaceDelete` | Y | - | - | - |
| `WorkspaceTransfer` | Y | - | - | - |
| `MembersView` | Y | Y | Y | - |
| `MembersInvite` | Y (Admin/Member/Guest) | Y (Member/Guest) | - | - |
| `MembersManage` | Y (Admin/Member/Guest) | Y (Member/Guest) | - | - |
| `TodoView` | Y (all) | Y (all) | Y (all) | asg |
| `TodoCreate` | Y | Y | Y | - |
| `TodoUpdate` | Y | Y | Y | - |
| `TodoComplete` | Y | Y | Y | - |
| `TodoDelete` | Y | Y | own | - |
| `TodoAssign` | Y | Y | Y | - |
| `CommentCreate` | Y | Y | Y | asg |
| `CommentModerate` | Y | Y | - | - |
| `OrganizationManage` | Y | Y | - | - |
| `ReportsView` | Y | Y | - | - |
| `ReportsMembers` | Y | Y | - | - |
| `ReportsExport` | Y | Y | - | - |

Additional constraints:

- `WorkspaceArchive/Delete/Transfer` are Owner-only; an Admin cannot archive, delete or transfer.
- `MembersManage` cannot target the Owner or the caller; an Admin cannot modify another Admin.
- `MembersInvite` cannot invite an `Owner`; an Admin cannot invite an `Admin`.
- `TodoDelete` for a Member is `own` only; `own` means `todo.owner_user_id == caller`.
- A Guest's `TodoView` and `CommentCreate` are limited to todos where an active `todo_assignees` row exists for the Guest.
- Archived workspace: all mutating permissions are denied except `WorkspaceDelete`; reads remain for active members.
- Deleted workspace: all routes return `404` to everyone except the retention job.

## 8.4 Todo visibility and operation matrix

| Caller | Personal todo | Workspace todo, not Guest | Workspace todo, Guest assigned | Workspace todo, Guest not assigned |
| --- | --- | --- | --- | --- |
| Owner of personal todo | view/edit/delete | n/a | n/a | n/a |
| Other user | 404 | n/a | n/a | n/a |
| Workspace Owner | n/a | view/edit/delete/assign/comment | view/edit/delete/assign/comment | view/edit/delete/assign/comment |
| Workspace Admin | n/a | view/edit/delete/assign/comment | view/edit/delete/assign/comment | view/edit/delete/assign/comment |
| Workspace Member | n/a | view/edit/assign/comment; delete own only | view/edit/assign/comment; delete own only | view/edit/assign/comment; delete own only |
| Workspace Guest | n/a | 404 | view/comment only | 404 |
| Non-member | n/a | 404 | 404 | 404 |
| PlatformAdministrator, non-member | n/a | 404 | 404 | 404 |

Restore is allowed for the deleter, the workspace Owner/Admin, within 30 days; otherwise `410 retention_expired` or `404`.
Archived todo is read-only: `UpdateTodo`, `CompleteTodo`, `ReopenTodo`, `AssignTodo`, `CommentCreate`, reminders and recurrence updates return `409 todo_archived` (or `404` if the caller cannot see it).

## 8.5 Admin route matrix

| Route | StandardUser | SupportAdministrator | PlatformAdministrator | PlatformAdministrator without MFA |
| --- | --- | --- | --- | --- |
| `GET /admin/users`, `/admin/users/{id}` | 403 or 404 | 200 | 200 | 200 |
| `GET /admin/audit-events`, `/admin/email-deliveries` | 403 | 200 | 200 | 200 |
| `POST /admin/users/{id}/disable`, `/reactivate` | 403 | 403 | 204 | **403 `mfa_required_for_role`** |
| `PUT /admin/users/{id}/roles` | 403 | 403 | 204 | **403 `mfa_required_for_role`** |

`403` vs `404` for a StandardUser: admin routes return `403` because the route namespace is known to exist; they do not return `404`. A non-existent user id on an allowed admin route returns `404`.

Admin guards:

- Cannot modify own roles or disable own account (`409 admin_guard`).
- Cannot remove or disable the last active `PlatformAdministrator` (`409 admin_guard`).
- Cannot grant a role the caller does not hold (`409 privilege_escalation`).
- Every write is audited; audit write and state change are in one transaction.

## 8.6 Hidden-resource behaviour by module

| Situation | Response |
| --- | --- |
| Another user's personal todo | `404 not_found` |
| Workspace route with no active membership | `404 not_found` |
| Workspace route where workspace is soft-deleted | `404 not_found` |
| Guest requesting an unassigned workspace todo | `404 not_found` |
| Member requesting a workspace they do not belong to | `404 not_found` |
| Invitation token unknown | `404 invitation_not_found` |
| Invitation expired/cancelled/rejected | `410 invitation_expired` / `invitation_unavailable` |
| Another user's notification id | `404 not_found` |
| Another user's session id | `404 not_found` |
| Another user's category/tag id | `404 not_found` |
| Visible workspace todo but missing `TodoDelete` | `403 permission_denied` |
| Visible comment but not author/moderator | `403 permission_denied` |
| Known admin route with insufficient global role | `403 permission_denied` |

## 8.7 Antiforgery coverage rule

| Method | Rule |
| --- | --- |
| `GET`, `HEAD`, `OPTIONS` | No antiforgery. |
| `POST`, `PUT`, `PATCH`, `DELETE` on an authenticated session | **Antiforgery required.** Missing/invalid → `400 antiforgery_invalid`, before handler work. |
| `POST` on an explicitly Anon route (`register`, `login`, `confirm-email`, `resend-confirmation`, `forgot-password`, `reset-password`, `invitations/preview`, `invitations/accept`, `invitations/reject`, `auth/passkeys/*`) | Exempt from session antiforgery; protected by rate limiting, token binding and origin checks. |
| Admin writes | Antiforgery **and** `amr=mfa` for PlatformAdministrator writes. |

The integration suite enumerates every state-changing route from OpenAPI and asserts `400 antiforgery_invalid` without the header (and without the cookie), except the Anon allow-list. A new state-changing route that is not in either list fails the test.

## 8.8 IDOR and cross-tenant sweep

For every route with an `{id}` parameter, the sweep:

1. Creates two users, two workspaces, two personal todos, two workspace todos, two comments, two categories/tags, two reminders, two notifications, two sessions.
2. Calls the route as user A with user B's ids.
3. Requires `404` (or `403` only where §8.6 says the resource is visible).
4. Repeats as a non-member and as a PlatformAdministrator non-member.
5. Asserts no response body contains B's title, email, comment body or token.

A route added without a sweep case fails CI.

# 9. Concurrency, Idempotency and Time Handling

## 9.1 ETag and optimistic concurrency

| Resource | Version source | Requires `If-Match` | Stale behaviour |
| --- | --- | --- | --- |
| `Todo` | `todo_items.xmin` | `PATCH /todos/{id}` | `409 concurrency_conflict` |
| `Workspace` | `workspaces.xmin` | `PATCH /workspaces/{id}` | `409 concurrency_conflict` |
| `WorkspaceMember` | `workspace_members.xmin` | No (role change is compare-free) | A concurrent change may still produce `409 concurrency_conflict` from EF; the handler reloads and re-evaluates |
| `Category`, `Tag` | `categories.xmin` / `tags.xmin` | `PATCH` | `409 concurrency_conflict` |
| `RecurrenceRule` | `recurrence_rules.xmin` | `PATCH` | `409 concurrency_conflict` |
| `Subtask` | `subtasks.xmin` | No; `PATCH` uses `updatedAt`/id | `409 concurrency_conflict` on EF race |
| `Comment` | `todo_comments.xmin` | No; author/moderator edit | Last write wins within the authorization rule; revision row preserves history |
| `Notification` | none | No | Mark-read is idempotent |
| `Session` | none | No | Revoke is idempotent |

Rules:

- `GET` returns `ETag: W/"<xmin>"` and `Cache-Control: no-store` for authenticated resources.
- A mutation with a missing `If-Match` on a resource that requires it returns `428 precondition_required`.
- On `DbUpdateConcurrencyException`, the handler reloads once. If the target state is already reached, return `200` (idempotent success); otherwise return `409 concurrency_conflict` with the current ETag in the body.
- `CompleteTodo`, `ReopenTodo`, `DeleteTodo`, `RestoreTodo`, `ArchiveTodo`, `UnarchiveTodo`, `StopRecurrence`, `DeleteReminder`, `MarkAsRead`, `WatchTodo`, `UnwatchTodo`, `AssignTag`, `RemoveTag` are idempotent and do **not** require `If-Match`.

## 9.2 Idempotency keys

`POST` endpoints that create a resource or trigger an external effect accept an optional `Idempotency-Key` header (1–128 chars, client-generated). The behaviour:

1. If `(user_id, route, key)` exists in `idempotency_keys`, return the stored response without re-running the handler.
2. Otherwise run the handler, and in the same transaction insert the key with the response status/body.
3. A retry with the same key and a different body returns `409 idempotency_key_reused`.
4. Keys expire after 24 hours (retention job).

Required idempotency keys: `POST /workspaces/{id}/invitations`, `POST /invitations/accept`, `POST /todos/{id}/assignees`, `POST /todos/{id}/comments`, `POST /todos/{id}/reminders`, `POST /todos/bulk`, `POST /admin/users/{id}/disable`, `POST /admin/users/{id}/reactivate`. Optional elsewhere.

Natural idempotency is preferred where it exists:

- `ux_wm_active`, `ux_wi_pending`, `ux_assignee_active`, `ux_rem_dedupe`, `ux_notif_dedupe`, `ux_todo_occurrence` prevent duplicates.
- State methods return `false` when already in the target state and the handler returns success without side effects.

## 9.3 Time rules

| Concern | Rule |
| --- | --- |
| Clock | `TimeProvider` only. `DateTimeOffset.UtcNow` and `DateTime.Now` are forbidden (AT-05). |
| Instants | Stored as `timestamptz`; serialized as ISO 8601 with `Z`. |
| User time zone | `asp_net_users.time_zone_id`, IANA; `UTC` default. Changing it does not rewrite stored instants. |
| Recurrence | `start_local` is `timestamp without time zone`; `time_zone_id` is IANA; conversion uses NodaTime `ResolveLocal` with `Resolvers.LenientResolver`. |
| DST spring-forward gap | Non-existent local time shifts forward by the gap. |
| DST fall-back ambiguity | Resolves to the earlier instant. |
| Month-end | Day beyond month length clamps to the last day; `-1` always means last day. |
| Leap day | Yearly 29 Feb in a non-leap year becomes 28 Feb. |
| Reporting buckets | Day/week boundaries are computed in the user's time zone, then converted to UTC for query bounds. |
| Reminder `BeforeDue` | `remind_at_utc = due_at - offset`; if that is in the past at create, `400 reminder_in_past`. |
| Worker time | Workers use `TimeProvider.GetUtcNow()`; tests use `MutableTimeProvider`. |
| Idempotency key TTL | 24 hours by `created_at`. |

## 9.4 Recurrence calculation contract

Occurrence *n* (0-based) is computed from the rule start, not from the previous occurrence, so there is no drift:

| Frequency | Local date and time of occurrence *n* |
| --- | --- |
| Daily | `start_local + n * interval` days |
| Weekly | Weeks stepping by `interval`; inside each week the sorted `by_weekdays`; occurrences before `start_local` skipped |
| Monthly | Month `start + n * interval`; day = `by_month_day` or the start day; `-1` or beyond month length clamps to the last day |
| Yearly | `start_local + n * interval` years; 29 Feb becomes 28 Feb in non-leap years |

Golden tests cover `America/New_York`, `Europe/London`, `Australia/Lord_Howe` and `Asia/Ho_Chi_Minh`.

## 9.5 Transaction boundaries

| Operation | Boundary |
| --- | --- |
| Normal slice | One `SaveChangesAsync`; all writers add rows to the same context. |
| Cascade (workspace delete, member removal, category/tag delete) | `InTransactionAsync` around set-based SQL plus the audit/notification rows. |
| Worker cycle | One transaction per claimed item or per recurrence rule; batch failure of one item does not roll back others. |
| Accept invitation | Conditional `UPDATE ... WHERE status='Pending'` plus membership insert in one transaction. |
| Disable user / revoke sessions | User row, all sessions and audit in one transaction. |
| Account deletion request | User status, sessions and audit in one transaction; physical purge later. |
| Reporting | Read-only; one query per aggregate/bucket; no transaction needed. |

## 9.6 State machines

A transition not listed is rejected with `409 invalid_state_transition`, except repeated idempotent calls that target the current state.

| Entity | Transitions |
| --- | --- |
| Todo | `(new) → Pending`; `Pending ↔ InProgress` (UpdateTodo); `Pending or InProgress → Completed` (CompleteTodo); `Completed → Pending` (ReopenTodo). Orthogonal flags: `archived_at`, `deleted_at` |
| Subtask | `(new) → Open`; `Open ↔ Completed`; delete is terminal |
| Invitation | `(new) → Pending`; `Pending → Accepted, Rejected, Cancelled, Expired`; `Pending → Pending` on resend (new `token_hash`, new expiry; old token stops working). Terminal states never move |
| Workspace | `Active → Archived → Deleted`; `Active → Deleted` |
| Member | `Active → Removed` or `Left` (terminal; re-joining adds a new row) |
| Reminder | `Scheduled → Processing → Sent`; `Scheduled or Processing → Cancelled`; `Scheduled → Skipped`; `Skipped → Scheduled` (reinstated); `Processing → Scheduled` when a lease expires; `Processing → Failed` after 5 attempts |
| Recurrence rule | `Active ↔ Paused`; `Active or Paused → Ended` (terminal) |
| Email delivery | `Queued → Sending → Sent`; `Sending → RetryScheduled → Sending`; `Sending → Failed`; `Queued → Suppressed` |
| Account | `Active ↔ Disabled`; `Active → PendingDeletion → Deleted` (30-day grace; cancellation allowed before purge) |
| Notification | `Unread ↔ Read`; no delete |

# 10. Per-Slice Behaviour

Each slice below follows the contract in §4.6: load → authorize → entity method → writers → one save. This section states the parts that are easy to get wrong. Slices not listed explicitly follow the same template and the rules in §10.12.

## 10.1 Identity remainder

### 10.1.1 Register, confirm and resend

**Register (`POST /auth/register`, Anon)**
1. Normalize email (NFKC, trim, lower). Validate password policy and display name.
2. If `invitationToken` is present, hash and load the invitation. It must be `Pending`, not expired, and its normalized email must equal the registration email; otherwise `404 invitation_not_found`, `410 invitation_expired`, or `403 email_mismatch`. The token is preserved in the response context only as an invitation reference; the raw token is not stored.
3. If the email exists, return `409 email_already_registered` (TD-V2-08) after the same password hashing work as a successful path; do not reveal account status.
4. Create `TodoIdentityUser` with `EmailConfirmed=false`, `Status=Active`, `TimeZoneId=UTC` (or the supplied valid zone), `Locale=en`, `DisplayName`.
5. Assign `StandardUser`.
6. Enqueue a confirmation email through `IEmailQueue` (encrypted token payload) in the same transaction.
7. Audit `AccountRegistered` (no email or invitation token in `data`). Return `201 { userId }` and, when an invitation was validated, `invitation` metadata (workspace name and role) so the client can complete the accept flow after confirmation. Membership is **not** created here; `POST /invitations/accept` does that and checks the token again.

**Confirm email (`POST /auth/confirm-email`, Anon)**
1. `UserManager.ConfirmEmailAsync`. Invalid → `400 token_invalid`; expired → `410 token_expired`.
2. Already confirmed → `204` without changing state (idempotent).
3. Audit `EmailConfirmed`; do not re-send.

**Resend (`POST /auth/resend-confirmation`, Anon, rate-limited)**
1. Always return `202`, whether or not the email exists or is confirmed (anti-enumeration).
2. If an unconfirmed account exists, issue a new token and enqueue a new email; old tokens remain valid per Identity policy unless `UpdateSecurityStamp` is chosen. This spec keeps old tokens valid until expiry (Identity default) and rate-limits to 3 per hour per email.
3. Audit `AccountNotice` only when an account was found; the audit `data` does not contain the email.

### 10.1.2 Login, MFA and sessions

**Login (`POST /auth/login`)**
1. Rate limit by IP and email. Normalize email; load user.
2. Unknown email: hash a dummy password to equalize timing; return `401 invalid_credentials`; audit `LoginFailed`.
3. `Status != Active` → `401 invalid_credentials`; audit the real reason internally.
4. `CheckPasswordSignInAsync(lockoutOnFailure: true)`. Wrong → audit `LoginFailed`, `401`. Locked → audit `AccountLockedOut`, `403 account_locked` + `Retry-After`.
5. Correct password, unconfirmed email and confirmation required → `403 email_not_confirmed`.
6. `TwoFactorEnabled` → issue a partial two-factor cookie, return `{status:"MfaRequired"}`; no `user_sessions` row yet.
7. Otherwise create `UserSession` (`sid`, IP, user agent, persistent flag, expiry), sign in with claims `sub`, `sid`, `tz`, `amr`, `locale`; audit `LoginSucceeded`; one save. Return `{status:"Authenticated"}`.

**MFA verify (`POST /auth/login/mfa`)**
1. Require the partial ticket; `SignInManager.TwoFactorAuthenticatorSignInAsync` with lockout.
2. Invalid → `401 invalid_code`, increment failures; too many → `429`.
3. Valid → create the session (as above), audit `LoginSucceeded` with `amr=mfa`. The session is fully authenticated only now. If `rememberBrowser=true`, issue Identity's two-factor remember-browser cookie for `Identity:RememberedBrowserDays`; this is a cookie preference, not a `user_sessions` row, and it is revoked when MFA is disabled or the security stamp rotates.

**Recovery code (`POST /auth/login/recovery-code`)**
1. Same partial-ticket rule; `TwoFactorRecoveryCodeSignInAsync`.
2. Each code is single-use; a used code → `401 invalid_code`; audit `RecoveryCodeUsed` on success.

**Logout (`POST /auth/logout`)**
1. Revoke the current `sid` (`revoked_reason=UserLogout`), sign out the cookie, audit `SessionRevoked`.
2. Repeated logout is `204` and does not create a second audit row for the same session (guard on `revoked_at IS NULL`).

**Get current user / profile**
1. `GET /me` reads the session's user; never accepts an id.
2. `GET /me/profile` adds profile fields; `PATCH /me/profile` validates and updates `display_name`, `avatar_url`, `locale`, `time_zone_id`, `updated_at`. Time-zone change does not rewrite todo instants.
3. `PATCH /me/preferences` updates `locale` and `time_zone_id` only; unknown fields are ignored.

**Change password (`PUT /me/password`)**
1. Require current password and matching confirmation.
2. `ChangePasswordAsync`; on failure `400 invalid_current_password` or validation.
3. Revoke all **other** sessions (`revoked_reason=PasswordChanged`), keep the current session, rotate the security stamp, audit `PasswordChanged`; one transaction.
4. Enqueue a mandatory `SecurityAlert` email.

**Reset password**
1. `POST /auth/forgot-password`: always `202`; if the account exists and is active, enqueue a reset token; audit `PasswordResetRequested` without email.
2. `POST /auth/reset-password`: validate token; invalid `400`, expired `410`; set the new password; revoke all sessions; rotate the stamp; audit `PasswordResetCompleted`; enqueue `SecurityAlert`; return `204`.

**MFA setup/enable/disable**
1. Setup requires the current password; generate an authenticator key; return the shared key and `otpauth` URI once. Do not enable yet.
2. Enable requires a valid code from the pending key; enable `TwoFactorEnabled`; generate 10 recovery codes; return them once; audit `MfaEnabled`; store hashes only.
3. Regenerate recovery codes requires the current password and MFA; invalidate old codes; audit `RecoveryCodesRegenerated`.
4. Disable requires the current password **and** a valid code; disable MFA; invalidate recovery codes; revoke other sessions; audit `MfaDisabled`; enqueue `SecurityAlert`. If the user holds `PlatformAdministrator`, require MFA to remain or return `403 mfa_required_for_role`.

**Email change**
1. `POST /me/email/change`: require password; new email must be unique; store the pending email and token (Identity `ChangeEmail` token or a dedicated protected token); keep the old email confirmed until confirmation; audit `EmailChangeRequested`; enqueue a confirmation to the **new** address; return `202`.
2. `POST /me/email/confirm`: validate the token bound to the user and the pending email; set the new email and `EmailConfirmed=true`; clear the pending state; audit `EmailChanged`; revoke other sessions; return `204`.
3. A second confirm with the same token is `204` and does not re-apply.

**Sessions**
1. `GET /me/sessions`: rows for the caller, `isCurrent` from `sid`, never another user's rows; mask IP to the first three octets if policy requires, or return it as stored to the owner.
2. `DELETE /me/sessions/{id}`: `404` if not the caller's; revoke; audit `SessionRevoked`; if it is the current session, clear the cookie and return `204`.
3. `DELETE /me/sessions`: revoke all except the current (or all if `includeCurrent=true` is explicitly sent and confirmed); audit `AllSessionsRevoked`; require password.

**Account deletion**
1. `DELETE /me` requires password and explicit confirmation text (for example the user's email). If the user owns any active workspace, return `409 owns_workspaces` and list the workspace ids (visible to the owner).
2. Otherwise set `Status=PendingDeletion`, `deletion_requested_at=now`, revoke all sessions, audit `AccountDeletionRequested`; return `202` with the purge date.
3. `POST /me/deletion/cancel` clears the flag if still within the grace period and the account is not yet purged; audit.
4. The retention job purges or anonymizes after 30 days. Authored workspace comments remain but the author display becomes "Deleted user"; personal todos are purged.

### 10.1.3 Admin user administration

**SearchUsers (`GET /admin/users`)**
1. Require `SupportAdministrator` or `PlatformAdministrator`.
2. Filters: `q` (email/display name, escaped `ILIKE`), `status`, `role`; deterministic order `created_at DESC, id`.
3. Return only safe fields. Audit `AdminUserSearched` with the filter hash, not the raw query if it contains an email; or record the query only when policy allows it.
4. A StandardUser gets `403`.

**GetUserDetails (`GET /admin/users/{id}`)**
1. Same roles; `404` for unknown id.
2. Return safe fields plus global roles, MFA state, session count, workspace count. Never return password hashes, security stamps, tokens or recovery codes.

**DisableUser (`POST /admin/users/{id}/disable`)**
1. Require `PlatformAdministrator` + `amr=mfa`; reason 1–500.
2. Cannot target self, the last active PlatformAdministrator, or a user who is already disabled (idempotent `204`).
3. In one transaction: `Status=Disabled`, `disabled_at`, `disabled_reason`, `disabled_by_user_id`; revoke all sessions; rotate security stamp; audit `AccountDisabled` with reason; enqueue `SecurityAlert` to the user.
4. The user can no longer authenticate; existing cookies fail the session/stamp check on the next request.

**ReactivateUser (`POST /admin/users/{id}/reactivate`)**
1. Require `PlatformAdministrator` + `amr=mfa`.
2. Cannot target an account in `PendingDeletion` (must cancel deletion first) or a non-disabled account (idempotent `204`).
3. Clear `disabled_*`, set `Status=Active`, rotate stamp, audit `AccountReactivated`. Do not auto-restore sessions.

**AssignGlobalRole (`PUT /admin/users/{id}/roles`)**
1. Require `PlatformAdministrator` + `amr=mfa`.
2. Validate distinct roles; `StandardUser` always present; cannot grant a role the caller does not hold (`409 privilege_escalation`); cannot remove the last PlatformAdministrator; cannot change own roles.
3. In one transaction: update `asp_net_user_roles`; audit `GlobalRoleAssigned`/`GlobalRoleRemoved` with before/after; revoke the target's sessions so claims refresh; return `204`.
4. If MFA is required for the granted role, the target must enroll at next login; do not silently grant `amr=mfa`.

## 10.2 Todo remainder

### 10.2.1 CreateTodo with workspace scope

1. Validate title/description/priority/due date; `workspaceId` and `categoryId` optional.
2. If `workspaceId` is present: load workspace; no membership → `404`; `TodoCreate` → `403`; `Archived` → `409 workspace_archived`; `Deleted` → `404`.
3. If `categoryId` is present: load category; must be visible in the same scope (personal category for a personal todo; workspace category for that workspace); otherwise `404`/`400 category_scope_mismatch`.
4. `OwnerUserId` = caller; `WorkspaceId` immutable.
5. Add `TodoItem`, `TodoCreated` activity (workspace id when present). One save. Return `201` with `Location` and `ETag`.

### 10.2.2 GetTodos / GetTodo

1. Base query: `access.VisibleTo(db.TodoItems.AsNoTracking(), userId)`.
2. `scope=personal` adds `WorkspaceId == null`; `scope=workspace` requires `workspaceId`, an active membership (else `404`) and `TodoView`.
3. `state=active` excludes deleted and archived; `archived` returns archived only; `deleted` returns the caller's own deleted personal todos or, for Owner/Admin, the workspace's deleted todos within 30 days (`IgnoreQueryFilters`, allow-listed).
4. Filters: status/priority arrays, due range, `overdue` (`status <> Completed AND due_at < now`), category, tags (`Any` or `All`), `assignedToMe`.
5. Search: trimmed `q` ≤ 100; `to_tsvector('simple', title || ' ' || coalesce(description,'')) @@ websearch_to_tsquery('simple', q)`; with `q` and no sort, order by rank then `id`.
6. Sort allow-list; `dueAt` nulls last; priority order Urgent > High > Medium > Low; always `ThenBy(id)`.
7. Project to `Todo` with tags, assignees and subtask progress through one batched query or correlated subqueries; no per-row queries.
8. `GET /todos/{id}` uses `GetAsync`; `View != Allowed` → `404`; returns ETag.

### 10.2.3 UpdateTodo

1. Load by id; deleted → `404`.
2. `GetAsync`: `View != Allowed` → `404`; `Edit != Allowed` → `403`.
3. Archived todo → `409 todo_archived`; archived workspace → mutating denied.
4. JSON merge-patch. `workspaceId` is immutable → `400 workspace_immutable`. `status` may only move `Pending ↔ InProgress`; `Completed` → `400 use_complete_endpoint`.
5. Category must be usable in the same scope; `null` clears.
6. If `dueAt` changed, call `IReminderScheduler.OnTodoDueChangedAsync` (R3; no-op in R2 if the scheduler is not registered).
7. `TodoItem.Update(...)` returns whether anything changed. Only when `true`: set `UpdatedAt`, add `TodoUpdated` activity with changed field names (never values that may be sensitive). One save.
8. Stale `If-Match` → `409 concurrency_conflict`.

### 10.2.4 CompleteTodo / ReopenTodo

**Complete**
1. Load; `View` → `404`, `Edit` → `403`.
2. `todo.Complete(userId, now)`; `false` → `200` with current todo, no side effects.
3. On `true`: `TodoCompleted` activity; `reminders.SkipForTodoAsync(todoId, "completed")`; if a recurrence rule exists with `AfterCompletion` and this is the latest occurrence, set `next_occurrence_utc`; for workspace todos, notify watchers except the actor (`TaskCompleted`, email off).
4. One save. Concurrency exception: reload once; if now `Completed`, `200`; else `409`.

**Reopen**
1. `Completed → Pending`; clear `completed_at`/`completed_by_user_id`.
2. `TodoReopened` activity; `reminders.ReinstateForTodoAsync`; if already pending, `200` with no side effects.

### 10.2.5 Delete / Restore

**Delete**
1. `GetAsync`: `View` → `404`; `Delete` → `403`.
2. Already deleted → `204` (idempotent).
3. Set `deleted_at`, `deleted_by_user_id`; add `TodoDeleted`; call `reminders.SkipForTodoAsync(todoId, "deleted")`; one save.
4. Workspace Owner/Admin may delete any workspace todo; a Member only their own; a Guest cannot delete.

**Restore**
1. Load with `IgnoreQueryFilters`; not found → `404`; not deleted → `409 not_deleted`.
2. Authorize: the deleter, the personal owner, or a workspace Owner/Admin; within 30 days (`410 retention_expired`).
3. Clear `deleted_at`/`deleted_by_user_id`; add `TodoRestored`; `reminders.ReinstateForTodoAsync`; one save.

### 10.2.6 Archive / Unarchive

1. Load and authorize `Edit`; archived todo can be unarchived by the same caller.
2. Archive sets `archived_at=now`; unarchive clears it. Idempotent: already archived/unarchived → `200` with no side effects.
3. Add `TodoArchived` / `TodoUnarchived` activity only on change.
4. Archived todos are excluded from `state=active`, reminders are skipped, and all mutations except unarchive/delete/restore return `409 todo_archived`.
5. Archiving is orthogonal to status: a completed todo can be archived; an archived todo cannot be completed until unarchived.

### 10.2.7 Subtasks

**Create**
1. Todo must be visible and `Edit`; archived → `409`.
2. Title 1–200; count active subtasks < 100 else `409 too_many_subtasks`.
3. `sort_order = (max existing sort_order + 1024)`; add `SubtaskAdded` activity; one save.

**Update / complete**
1. Subtask must belong to the todo; `404` otherwise.
2. `isCompleted=true` sets `completed_at=now`; `false` clears it. Repeated completion is safe (`200`, no duplicate activity).
3. Add `SubtaskUpdated` or `SubtaskCompleted` activity only on change.
4. Completing all subtasks does **not** complete the parent (TD-V2-11).

**Reorder**
1. Body `ids` must contain exactly the parent's subtask ids (set equality), else `400 ids_mismatch`.
2. In one transaction, assign `sort_order = 1024 * position` for each id; the deferred unique constraint allows the swap.
3. Add `SubtaskReordered` activity with the id order. Stale/parallel reorder → `409 concurrency_conflict`.

**Delete**
1. `204` idempotent; `SubtaskDeleted` activity; remaining orders are not renumbered (gaps are fine).

### 10.2.8 Bulk update

1. `ids` 1–100, distinct; `patch` contains only `priority`, `dueAt`, `status` (`Pending`/`InProgress`) and `categoryId`.
2. Load through `VisibleTo`; any id not visible → `404` **for the whole request** (no partial leak) or `400 mixed_scope` when ids span personal and workspace scopes. Choose `400 mixed_scope` for scope mixing and `404` for a hidden id.
3. Authorize `Edit` on every todo; any failure → `403` and no writes (all-or-nothing).
4. Apply the patch, write one `TodoUpdated` activity per changed todo, set `UpdatedAt`; one save.
5. Return `{ updated, skipped }`; `skipped` counts todos already in the target state.
6. This is the only bulk route; there is no bulk delete in this increment.

## 10.3 Workspaces

### 10.3.1 CreateWorkspace

1. Validate `name` 1–100 and `description` ≤ 1,000.
2. Count owned active workspaces; ≥ 20 → `409 workspace_limit_reached`.
3. Add `Workspace` (`Active`, default settings), `WorkspaceMember` (`Owner`, `Active`, `joined_at=now`), audit `WorkspaceCreated`. One save.
4. Return `201` with `myRole=Owner`. `ux_wm_one_owner` and `Workspace.Create` guarantee BR-WS-001. Duplicate names are allowed (TD-V2-09).

### 10.3.2 UpdateWorkspace

1. Membership required (else `404`); `WorkspaceUpdate` required (Owner/Admin, else `403`).
2. Archived workspace → `409 workspace_archived`.
3. Merge-patch `name`/`description`; `settings` is not exposed this release.
4. Entity method returns changed; set `updated_at`; audit `WorkspaceUpdated` with changed field names; one save.
5. `If-Match` required; stale → `409`.

### 10.3.3 ArchiveWorkspace

1. Owner only; membership → `404`, wrong role → `403`.
2. Already archived → `200` idempotent, no side effects.
3. Set `status=Archived`, `archived_at=now`, `updated_at`; in the same transaction set all `Scheduled` reminders of the workspace to `Skipped` and pause its recurrence rules; audit `WorkspaceArchived`.
4. Archived workspace denies every mutating permission except delete; reads remain for active members.
5. Unarchive is **not** exposed in this release (see §2.6).

### 10.3.4 DeleteWorkspace

1. Owner only; body `confirmName` must equal the workspace name after trim, else `400 confirmation_mismatch`.
2. Already deleted → `204` idempotent.
3. One `InTransactionAsync`:
   ```sql
   UPDATE app.workspaces SET status='Deleted', deleted_at=@now, updated_at=@now WHERE id=@ws;
   UPDATE app.todo_items SET deleted_at=@now, deleted_by_user_id=@u WHERE workspace_id=@ws AND deleted_at IS NULL;
   UPDATE app.reminders SET status='Cancelled', updated_at=@now WHERE workspace_id=@ws AND status IN ('Scheduled','Processing');
   UPDATE app.recurrence_rules SET status='Ended', next_occurrence_utc=NULL, updated_at=@now WHERE workspace_id=@ws AND status<>'Ended';
   UPDATE app.categories SET deleted_at=@now WHERE workspace_id=@ws AND deleted_at IS NULL;
   UPDATE app.tags SET deleted_at=@now WHERE workspace_id=@ws AND deleted_at IS NULL;
   UPDATE app.workspace_invitations SET status='Cancelled', resolved_at=@now WHERE workspace_id=@ws AND status='Pending';
   ```
   plus audit `WorkspaceDeleted` and a `MemberRemoved`/`AccountNotice` notification to active members (in-app only, off by default for email).
4. The workspace disappears from every list immediately and atomically. Physical purge by `RunRetentionCleanup` after the retention period.
5. Test with a workspace of 50,000 todos for duration and lock impact (R-04).

### 10.3.5 TransferOwnership

1. Owner only.
2. Target must be an active `Admin` or `Member`; a Guest or non-member → `409 target_not_active_member`; self → `409 same_owner`.
3. One transaction: demote the old Owner member row to `Admin` **first**, promote the target to `Owner`, set `workspaces.owner_user_id=target`, update timestamps.
4. Audit `OwnershipTransferred` with both ids; notify both (`MemberRoleChanged`, email on for the new owner).
5. Both unique indexes remain satisfied because the old Owner is demoted before the new Owner is promoted. Exactly one active Owner after commit.

## 10.4 Members and invitations

### 10.4.1 InviteMember

1. Validate email (≤ 254, normalized) and role (`Admin`, `Member`, `Guest`; `Owner` → `400 invalid_role`).
2. Authorize `MembersInvite`; Admin may invite only `Member`/`Guest`; workspace must be `Active`; archived → `409 workspace_archived`.
3. If an active member already has that email → `409 duplicate_membership`. A pending invitation exists → `409 invitation_already_pending`.
4. Create token: 32 random bytes, base64url. Store `SHA256(token)`. `expires_at = now + 7 days`.
5. Add the invitation, audit `MemberInvited`, and `emailQueue.Enqueue(workspace-invitation, model with raw token, sensitive: true)`. One save; the invitation and its email are atomic.
6. Raw token exists only in the encrypted `protected_payload` and the email; it is nulled when delivery finishes. Response 201 with the invitation (no token).
7. Rate limit 20 invitations per hour per workspace. Idempotency key supported.

### 10.4.2 Accept / Reject invitation

**Accept**
1. Caller must have a confirmed email (else `403 email_not_confirmed`). Token from body.
2. Look up by `token_hash`; not found → `404 invitation_not_found`.
3. Expired or `expires_at <= now` → `410 invitation_expired`; `Cancelled`/`Rejected` → `410 invitation_unavailable`; accepted by the same user → `200` idempotent; accepted by another → `410`.
4. Caller's normalized email must equal `email_normalized`, else `403 email_mismatch`.
5. In one transaction: `UPDATE workspace_invitations SET status='Accepted', accepted_by_user_id=@u, accepted_at=now, resolved_at=now WHERE id=@id AND status='Pending' AND expires_at > now`. Zero rows means another request won: re-read and re-apply steps 3–4. Then insert the `WorkspaceMember` with the invited role; a unique violation on `ux_wm_active` is treated as already a member.
6. Side effects: audit `InvitationAccepted`; notify Owner and Admins (`MemberJoined`, email off). Return `200 { workspaceId }`.

**Reject**
1. Same token/email rules; only the intended recipient.
2. Conditional `UPDATE ... SET status='Rejected', resolved_at=now WHERE id=@id AND status='Pending'`; zero rows and already rejected → `204` idempotent; cancelled/expired → `410`.
3. Audit `InvitationRejected`; no notification to the workspace (the inviter may see the status via `GetInvitations`).

**Cancel**
1. `MembersInvite` required; only `Pending` can be cancelled, else `409 not_pending`.
2. Set `Cancelled`, `resolved_at`; audit `InvitationCancelled`; `204`.

**Resend**
1. Only `Pending` and not expired; expired → `409 invitation_expired` (create a new invitation instead).
2. Rotate `token_hash`, set a new `expires_at=now+7d`, `updated_at`; enqueue a new email; audit `InvitationResent`; `202`.
3. Old token stops working immediately because the hash is replaced.
4. Rate limit 3 per invitation per hour.

### 10.4.3 Members, roles, removal, leaving

**GetWorkspaceMembers**
1. Membership + `MembersView`; non-member → `404`; Guest → `403`.
2. Return display name, avatar, role, joined date; full email only for Owner/Admin.
3. Paged, deterministic order by `joined_at, id`.

**ChangeMemberRole**
1. `MembersManage`; cannot target the Owner (`409 final_owner`) or self (`409 admin_guard`); Admin cannot modify Admin (`403`).
2. Validate role; demoting the last Owner is impossible because the target cannot be the Owner.
3. Update the member row; audit `MemberRoleChanged` with old/new; notify the member (`MemberRoleChanged`, email off); one save.
4. Effective on the next request. No `If-Match` required; concurrent changes may yield `409 concurrency_conflict`.

**RemoveMember**
1. `MembersManage`; cannot target the Owner (`409 final_owner`) or self; Admin cannot remove Admin.
2. One transaction: member `status=Removed`, `ended_at`, `removed_by_user_id`; then
   ```sql
   UPDATE app.todo_assignees SET unassigned_at=@now, unassigned_by_user_id=@actor
     WHERE workspace_id=@ws AND assignee_user_id=@uid AND unassigned_at IS NULL;
   DELETE FROM app.todo_watchers w USING app.todo_items t
     WHERE w.todo_id=t.id AND t.workspace_id=@ws AND w.user_id=@uid;
   UPDATE app.reminders SET status='Cancelled', updated_at=@now
     WHERE workspace_id=@ws AND recipient_user_id=@uid AND status IN ('Scheduled','Processing');
   ```
   plus audit `MemberRemoved` and a `MemberRemoved` notification to the removed user (email on).
3. Authored todos and comments remain (US-MEM-009); display name remains but access is gone.
4. Removed user gets `404` on workspace routes on the next request.

**LeaveWorkspace**
1. Active member; Owner → `409 owner_must_transfer`.
2. Same statements with `status=Left` and `removed_by_user_id=NULL`; audit `MemberLeft`; notify Owner/Admins (`MemberRemoved`, email off); `204`.
3. If the member was the last non-Owner, nothing else changes; the workspace still has an Owner.

## 10.5 Collaboration

### 10.5.1 AssignTodo / RemoveAssignee

1. `GetAsync`: not visible → `404`. Personal todo → `400 personal_todo_not_assignable`.
2. `WS:TodoAssign`; archived workspace → `409 workspace_archived`; archived todo → `409 todo_archived`.
3. Assignee must be an active member (`WorkspaceMembers`) else `409 assignee_not_member`. Max 10 active assignees else `409 too_many_assignees`.
4. Add `TodoAssignee`; the partial unique index maps a duplicate to `409 already_assigned`. Add `TodoAssigned` activity and, unless assignee = actor, `notify.NotifyAsync(TaskAssigned, sourceKey: "assign:{todoId}:{userId}:{assignedAt.Ticks}")`. One save.
5. Guests can be assigned; assignment makes the todo visible to them.
6. **Remove**: set `unassigned_at`, add `TodoUnassigned` activity and a `TaskUnassigned` notification (email off); repeat → `204` with no side effects.

### 10.5.2 Comments and mentions

**AddComment**
1. Todo must be workspace-scoped and visible; `CommentCreate`. A Guest can comment only on an assigned todo (already guaranteed by `View`).
2. `body` 1–5,000 trimmed; `mentionedUserIds` distinct, ≤ 20, each an active member who can view the todo (Guest: assigned), else `400 invalid_mention`. Validate all ids in one query.
3. Add `TodoComment` (`author_user_id=caller`, `mentioned_user_ids`), `CommentAdded` activity.
4. Notifications: one per recipient, author excluded. Mentioned users get `Mention`; assignees and watchers get `CommentAdded`; a mention wins over the plain comment notification for the same recipient. Source key `comment:{commentId}`.
5. One save. Return `201` with the comment.

**UpdateComment**
1. Author or `CommentModerate`; otherwise `403`; hidden comment → `404`.
2. Validate body; insert a `todo_comment_revisions` row with the old body; set `edited_at`; update mentions.
3. Only **new** mentions notify; removing a mention does not notify. Add `CommentEdited` activity; one save.

**DeleteComment**
1. Author or `CommentModerate`.
2. Soft delete (`deleted_at`, `deleted_by_user_id`); add `CommentDeleted` activity; no notification.
3. Repeated delete → `204` idempotent. A deleted comment is hidden from `GetComments`.

### 10.5.3 Activity and watchers

**GetTodoActivity**
1. Same visibility as `GetTodo`; `404` if hidden.
2. Oldest first (`occurred_at, id`), paged. Activity rows are append-only and never rewritten.
3. Return actor display name (or "Deleted user"), type and allow-listed `data`; never comment bodies or emails.

**WatchTodo / UnwatchTodo**
1. `Todo:view`; `PUT` inserts with conflict ignore, `DELETE` removes; both `204` and idempotent.
2. Watching does not grant access; it only affects notification recipients.
3. No activity row for a watch change (avoid noise).

## 10.6 Organization

### 10.6.1 Categories and tags CRUD

1. `name` 1–50 trimmed; `color` `#RRGGBB` or null.
2. Scope derived from `workspaceId`: absent → Personal (owner must be caller); present → Workspace (requires `OrganizationManage`, else `403`; non-member `404`).
3. Case-insensitive duplicate in the same scope → `409 duplicate_name`. Limits: 100 categories, 200 tags per scope.
4. Create: add row; audit only for workspace scope (`WorkspaceUpdated` is not reused; use `OrganizationChanged` in workspace audit `data`); return `201`.
5. Update: `If-Match`; scope immutable → `400 scope_immutable`; name/color only; audit for workspace.
6. Delete category: soft delete plus `UPDATE todo_items SET category_id = NULL WHERE category_id = @id` in the same transaction (todos are never deleted); audit.
7. Delete tag: soft delete plus `DELETE FROM todo_tags WHERE tag_id = @id`; audit.
8. Deletes are idempotent (`204`).

### 10.6.2 Assign/Remove tag and filtering

1. `Todo:edit`; todo must be visible; archived → `409 todo_archived`.
2. Tag must be in the same scope as the todo (personal tag → the caller's personal todos; workspace tag → todos of that workspace) else `409 tag_scope_mismatch`.
3. Max 20 tags per todo; duplicate assign is idempotent `204`; remove is idempotent.
4. `GetTodos` filters `tagId[]` with `tagMode=any|all`; `all` requires the todo to have every requested tag (group-by/having or count).
5. Category filter is a single id; category must be visible in the same scope, else `404`.

## 10.7 Scheduling

### 10.7.1 Recurrence

**Create**
1. `Todo:edit`; todo must be visible, not archived, not deleted; a live rule exists → `409 recurrence_exists`.
2. Validate frequency/interval/weekdays/month-day/end; `start_local` valid in `timeZoneId`; `Weekly` requires `byWeekdays`; `endsOn` XOR `maxOccurrences`.
3. `template_todo_id` = todo id; `owner_user_id` = todo owner; `workspace_id` = todo workspace.
4. Compute the first `next_occurrence_utc` at or after now; add the rule; audit (workspace scope); one save. Return `201`.
5. The template todo itself is not an occurrence; generated todos copy title/description/priority/category/workspace/owner.

**Update**
1. `Todo:edit`; `If-Match`; only future scheduling changes. Existing generated todos are never rewritten.
2. Recompute `next_occurrence_utc` from now; reset `occurrences_generated` only if the product policy says so; this spec keeps the counter and uses occurrence numbers based on the rule start (see §9.4). If the update would collide with an existing occurrence number, return `409 occurrence_conflict`.
3. Audit; one save.

**Stop**
1. `Todo:edit`; `mode=Pause` sets `Paused` and clears `next_occurrence_utc`; `mode=End` sets `Ended` and clears it. Both are idempotent (`204`).
2. Existing generated todos remain; no further occurrence is generated.
3. A paused rule can be resumed by `Update` with `status=Active` (same route, explicit field) if the product allows; this spec supports `PATCH` with `{status:"Active"}`.

### 10.7.2 Reminders

**Create**
1. `Todo:view`; todo must be visible, not deleted/archived (archived → `409 todo_archived`).
2. `Absolute` requires a future `remindAt`; `BeforeDue` requires a due date and a future computed time; past → `400 reminder_in_past`.
3. `recipientUserId` null = caller; another user requires `TodoAssign` and an active assignment.
4. Max 10 active reminders per recipient per todo; duplicate `(todo, recipient, kind, remind_at)` → `409 reminder_exists`.
5. Add the row; audit only for workspace todos; one save. Return `201`.

**Update**
1. Creator or `Todo:edit`; only `Scheduled` can change, else `409 reminder_not_scheduled`.
2. Recompute `remind_at_utc`; validate future (unless the reminder is already due and the policy allows a late update → `400 reminder_in_past`).
3. One save; audit; return `200`.

**Delete**
1. Creator or `Todo:edit`; set `Cancelled` if `Scheduled`/`Processing`, else idempotent `204`.
2. Cancellation commits before the response, so after the response no reminder can be sent (`ProcessReminders` uses a guarded final update; §11.2).

## 10.8 Notifications

### 10.8.1 Writer behaviour

`INotificationWriter.NotifyAsync`:

1. Load the recipient's preferences for the category, merging defaults when no row exists.
2. If `in_app_enabled`, add a `Notification` row with a rendered title/body in the recipient's locale (fallback `en`), `link_path`, `data`, and `source_key`.
3. If `email_enabled` (or the category is mandatory), add an `EmailDelivery` row with an encrypted payload. Mandatory categories bypass the preference.
4. Idempotency is `(recipient_user_id, source_key, category)`; a duplicate insert is ignored (the unique constraint is caught or `ON CONFLICT DO NOTHING`).
5. Never save; the caller saves once. Never include an inaccessible resource in the rendered text: the slice passes only safe arguments and the writer uses the already-loaded entity.

### 10.8.2 Inbox and read state

**GetNotifications**
1. Self only; query `recipient_user_id = caller`, order `created_at DESC, id`, paged.
2. `unreadOnly=true` filters `is_read=false`.
3. Return safe fields; `link_path` is a relative SPA path; never a token or an external URL.

**GetUnreadCount**
1. `COUNT(*) WHERE recipient_user_id=caller AND is_read=false`; return `{count}`.
2. This route is polled every 30 s by the frontend; it must use `ix_notif_unread`.

**MarkAsRead**
1. `UPDATE notifications SET is_read=true, read_at=now WHERE id=@id AND recipient_user_id=@caller AND is_read=false`.
2. Zero rows: if the row exists and is already read → `204`; if it does not belong to the caller → `404`; no other user's row can be changed.
3. No audit row for a read; this is not a security event.

**MarkAllAsRead**
1. `UPDATE ... WHERE recipient_user_id=@caller AND is_read=false`; `204`; idempotent.

### 10.8.3 Preferences

1. `GET` returns every category with the user's row merged over defaults, including a `mandatory` flag.
2. `PUT` accepts the full list or a partial list; unknown category → `400 unknown_category`; an attempt to disable `SecurityAlert` or `WorkspaceInvitation` → `400 mandatory_notification`.
3. Upsert rows; set `updated_at`; `204`.
4. Preferences affect future notifications only; existing rows are not rewritten (history is stable).

## 10.9 Reporting

All reporting queries start from `VisibleTo` or an explicit membership check. No projection tables (X-03).

### 10.9.1 Personal dashboard and trends

**GetPersonalDashboard**
1. `scope=personal`: personal todos owned by the caller, `deleted_at IS NULL AND archived_at IS NULL`.
2. `scope=all`: personal plus workspace todos assigned to the caller in workspaces where the caller is still an active member.
3. Totals: `total`, `completed`, `pending` (`status <> Completed`), `overdue` (`status <> Completed AND due_at < now`).
4. `dueToday` and `completedThisWeek` use the caller's `time_zone_id`, not UTC day boundaries.
5. Return `asOf` from `TimeProvider`; empty data returns zeros, not 404.
6. If `workspaceId` is supplied, it must be visible to the caller; else `404`.

**GetProductivityTrends**
1. `from`/`to` required or defaulted to the last 30 days; span ≤ 366 days.
2. Buckets are day or week in the caller's time zone; generate the bucket list in code and fill empty buckets with zero.
3. Count `created` by `created_at` and `completed` by `completed_at`, both converted to the reporting zone.
4. Exclude deleted/archived; exclude inaccessible workspace todos.
5. Return points in ascending date order.

### 10.9.2 Workspace dashboard and member summary

**GetWorkspaceDashboard**
1. Membership + `ReportsView`; non-member `404`; Member/Guest `403`.
2. Scope strictly to `workspace_id=@ws`; never include personal todos.
3. Same totals as the personal dashboard plus `memberCount` and `activeMemberCount`.
4. Archived workspace: reads allowed for Owner/Admin; deleted → `404`.

**GetMemberSummary**
1. `ReportsMembers`; Owner/Admin only.
2. Group `todo_assignees` joined to `todo_items` for the workspace; include members with no tasks with zeros.
3. Return display name, assigned, completed, overdue; never personal todos, emails or private profile fields.
4. Optional `from`/`to` filters completed counts; the date range uses the workspace's reporting zone (the caller's `time_zone_id` unless a workspace default is configured).

### 10.9.3 Export

**ExportTasksCsv**
1. Authorize: personal scope is self; workspace scope requires `ReportsExport`.
2. Apply the same filters as `GetTodos`, including `VisibleTo`.
3. Stream from an `IAsyncEnumerable`; UTF-8 BOM; RFC 4180; header row; `\r\n`.
4. Escape cells beginning with `=`, `+`, `-`, `@`, tab or CR by prefixing `'`. Quote cells containing comma, quote, CR or LF; double quotes inside.
5. Above 50,000 rows → `413 export_too_large` before streaming (count first or stop and fail before headers).
6. Rate limit exports; no caching of the response.
7. Columns: `Id, Title, Description, Status, Priority, DueAt, CompletedAt, CreatedAt, Workspace, Category, Tags, Assignees`.

**ExportTasksPdf (R4/DEF)**
1. Same authorization and filters; render a simple table with the same columns; no attachments or images.
2. `501 not_implemented` when the PDF feature flag is off.
3. Same 50,000-row limit and rate limit.

## 10.10 Administration and audit

### 10.10.1 Audit writer

`IAuditWriter.Security` and `.Workspace`:

1. Add a row with `occurred_at=now`, `event_type`, actor/subject, `correlation_id`, and an allow-listed `data` object.
2. Never store passwords, tokens, recovery codes, email bodies, comment bodies, or full IP addresses in `data` (IP has its own column).
3. Never save; the caller saves once.
4. Audit tables are insert-only for the application role; no update/delete route exists.
5. `RunRetentionCleanup` deletes rows older than `Retention:AuditDays` (365 default) with a bounded batch.

### 10.10.2 Audit read

**GetAuditHistory**
1. `SupportAdministrator` or `PlatformAdministrator`; filters `type`, `actorUserId`, `subjectUserId`, `from`, `to`; paged, newest first.
2. Return safe fields; `data` is already allow-listed.
3. Audit the read itself? No: reading audit is not a security event, but a high-volume read metric is recorded. If policy requires, add `AdminAuditRead` without recursion.

**GetWorkspaceAudit**
1. Owner/Admin of the workspace; `MembersView` plus an audit flag; non-member `404`.
2. Filters `type`, `from`, `to`; paged, newest first.
3. Return only workspace events; never platform security events.

### 10.10.3 Email delivery read

**GetEmailDeliveries**
1. Support/Platform Admin; filters `status`, `templateKey`, `from`, `to`; paged.
2. Return `id`, `toAddress` masked, `templateKey`, `status`, `attemptCount`, `nextAttemptAt`, `lastError` (sanitized code), `createdAt`, `sentAt`, `completedAt`.
3. Never return `protected_payload`, raw tokens, or the full email body.
4. A retry action is **not** exposed in this increment; operations can requeue by SQL or a future admin route.

## 10.11 Notification rules by slice

| Slice | Recipients | Category | Email default | Mandatory |
| --- | --- | --- | --- | --- |
| AssignTodo | assignee (not self) | `TaskAssigned` | on | no |
| RemoveAssignee | former assignee | `TaskUnassigned` | off | no |
| AddComment / UpdateComment | mentioned users (`Mention`); assignees and watchers (`CommentAdded`); never author | `Mention`, `CommentAdded` | on | no |
| ProcessReminders | reminder recipient | `ReminderDue` | on | no |
| InviteMember | invitee by email only | `WorkspaceInvitation` | mandatory | **yes** |
| AcceptInvitation | workspace Owner and Admins | `MemberJoined` | off | no |
| RemoveMember | affected member | `MemberRemoved` | on | no |
| ChangeMemberRole | affected member | `MemberRoleChanged` | off | no |
| TransferOwnership | old and new owner | `MemberRoleChanged` | on | no |
| CompleteTodo | watchers except actor | `TaskCompleted` | off | no |
| Password change/reset, MFA change, email change, disable | the user | `SecurityAlert` | mandatory | **yes** |
| DeleteWorkspace | active members | `AccountNotice` | off | no |

## 10.12 Rules for the remaining slices

| Slice group | Rules easy to miss |
| --- | --- |
| GetTodos with `state=deleted` | Only personal owner or workspace Owner/Admin, within 30 days; `IgnoreQueryFilters` is allow-listed. |
| RestoreTodo | Deleter, personal owner, or workspace Owner/Admin; `410 retention_expired` after 30 days. |
| ArchiveTodo | Independent of status; archived is read-only; reminders skipped; excluded from active lists. |
| Subtasks | Max 100; reorder exact-id set; `1024 * position`; completing all does not complete the parent. |
| BulkUpdate | All-or-nothing; `400 mixed_scope`; `404` for hidden id; one activity per changed todo. |
| GetAssignedTodos | `todo_assignees` joined through `VisibleTo`; paging on the joined query. |
| WatchTodo | `PUT` conflict-ignore, `DELETE` remove; both 204; view access required; no activity row. |
| Recurrence | One live rule per template; changing the schedule recomputes from now and never touches generated todos; stop is idempotent. |
| Reminders | Absolute future time; BeforeDue needs a due date; another recipient needs `TodoAssign` + assignment; max 10 per recipient; update only while `Scheduled`; delete idempotent after commit. |
| Notifications API | Own rows only (foreign ids 404); mark-read is a guarded update; preferences merge defaults; mandatory cannot be disabled. |
| Admin | MFA on writes; self/last-admin guards; sessions revoked; before/after audit; no secrets in responses. |
| Audit | Insert-only; retention; no update/delete routes; allow-listed `data`. |
| Reporting | `VisibleTo` or membership; never count personal todos in workspace totals; time-zone boundaries; CSV injection prefix. |

# 11. Background Jobs and Workers

## 11.1 Worker composition and safety

- Registered only when `Hosting:Role` is `worker` or `all`.
- One hosted service per job; each cycle catches exceptions per batch, logs with a correlation id and continues.
- All claim-based jobs use `FOR UPDATE SKIP LOCKED` with a lease (`claimed_until`), so multiple replicas are safe.
- A crashed worker's rows become claimable again when the lease expires.
- Every job is idempotent at the database level through the unique constraints in §5.
- Jobs never call user-facing handlers; they use the same domain entities and writers, and save once per item.

## 11.2 Claiming and retry pattern

```sql
WITH due AS (
  SELECT id FROM app.email_deliveries
  WHERE status IN ('Queued','RetryScheduled') AND next_attempt_at <= now()
    AND (claimed_until IS NULL OR claimed_until < now())
  ORDER BY next_attempt_at
  LIMIT @batch
  FOR UPDATE SKIP LOCKED)
UPDATE app.email_deliveries e
SET status = 'Sending',
    claimed_by = @worker,
    claimed_until = now() + interval '2 minutes',
    attempt_count = attempt_count + 1
FROM due WHERE e.id = due.id
RETURNING e.*;
```

The same pattern, with their own status columns, serves reminders and recurrence rules.

## 11.3 ProcessEmailQueue

| Property | Value |
| --- | --- |
| Interval | 5 s |
| Batch | 20 |
| Claim | rows in `Queued`/`RetryScheduled` with `next_attempt_at <= now` and an expired/no lease |
| Work | unprotect `protected_payload`; render the template (locale, fallback `en`); call `IEmailProvider.SendAsync(message, idempotencyKey: id)` |
| Success | `Sent`, `sent_at`, `completed_at`, `provider_message_id`, `protected_payload=NULL` |
| Transient failure | `RetryScheduled` after 1 min, 5 min, 15 min, 1 h, 3 h, 6 h |
| Permanent failure or 7th attempt | `Failed`, `completed_at`, `protected_payload=NULL`, metric and alert |
| Error text | `last_error` holds a sanitized code, never a body, link or token |
| Mandatory categories | `WorkspaceInvitation` and `SecurityAlert` are never suppressed; preference checks happen before enqueue, not here |

If the process crashes after claim and before send, the lease expires and the row is retried. If it crashes after send and before marking `Sent`, the provider idempotency key prevents a duplicate external send where the provider supports it; otherwise the window is accepted and documented (R-06).

## 11.4 ProcessReminders

| Property | Value |
| --- | --- |
| Interval | 30 s |
| Batch | 100 |
| Claim | `Scheduled` with `remind_at_utc <= now`, lease |
| Per reminder | claim (`Scheduled → Processing`), then guarded final update `UPDATE reminders SET status='Sent', processed_at=now() WHERE id=@id AND status='Processing'` |
| Zero rows | the reminder was cancelled/skipped meanwhile; **nothing is sent** |
| One row | `notify.NotifyAsync(ReminderDue, sourceKey: "reminder:{id}")`; save |
| Failure | `attempts++`; after 5 → `Failed`; metric |
| Late reminder | if the computed time is already past by more than the grace window, `Skipped` |

`DeleteReminder` sets `Cancelled` for `Scheduled`/`Processing` and commits before returning, so after the response no reminder can be sent. `IReminderScheduler` keeps rows consistent when todos change (due date moved, completed, deleted, restored, workspace archived or member removed).

## 11.5 GenerateRecurringTodos

| Property | Value |
| --- | --- |
| Interval | 60 s |
| Batch | 50 rules |
| Claim | `status='Active' AND next_occurrence_utc <= now()`, lease |
| Per rule | compute due occurrence numbers; insert new todos; insert `scheduled_occurrences`; update the rule |
| Max per cycle | 10 occurrences per rule; older than 30 days recorded as `Skipped` |
| Duplicate | `ux_todo_occurrence` makes a repeat impossible; on conflict treat as already generated |
| Error | store `last_error`, increment `recurrence_failures_total`, backoff; other rules continue |
| End | `max_occurrences` or `ends_on_local` reached → `status='Ended'`, `next_occurrence_utc=NULL` |
| AfterCompletion | leave `next_occurrence_utc=NULL` after generating; `CompleteTodo` sets the next one |
| Copy | title, description, priority, category, workspace, owner; **do not** copy assignees or reminders (TD-V2-13) |

Calculation is in §9.4; NodaTime is mandatory.

## 11.6 ExpireInvitations

| Property | Value |
| --- | --- |
| Interval | 15 min |
| Batch | 500 |
| Work | `UPDATE workspace_invitations SET status='Expired', resolved_at=now() WHERE status='Pending' AND expires_at <= now()` |
| Side effect | audit `InvitationExpired`? The event list in §5.3 does not include it; use `InvitationCancelled` with `data.reason='expired'` or add `InvitationExpired` as a stable type. This spec adds `InvitationExpired`. |
| Idempotent | only `Pending` rows are updated; a second run is a no-op. |

## 11.7 RunRetentionCleanup

| Property | Value |
| --- | --- |
| Schedule | daily 02:00 UTC |
| Bounded batches | yes; each batch commits, so a long purge does not hold one transaction |
| Todos | purge soft-deleted todos older than 30 days, children first (`subtasks`, `todo_tags`, `todo_assignees`, `todo_comments`/revisions, `todo_watchers`, `todo_activities`, `reminders`) |
| Sessions | delete expired/revoked sessions older than 30 days |
| Accounts | repair or anonymize `PendingDeletion` accounts after the grace period; refuse if the user still owns a workspace; delete personal data, retain workspace comments with "Deleted user" |
| Audit | delete rows older than `Retention:AuditDays` |
| Email | delete terminal `email_deliveries` older than `Retention:EmailDeliveryDays` |
| Notifications | delete read notifications older than `Retention:NotificationDays` |
| Idempotency | delete keys older than 24 hours |
| Metrics | counts per category; no PII in logs |

## 11.8 Worker observability and health

- `/health/live` and `/health/ready` on the worker role; readiness checks the database and the last cycle of each job.
- Gauge `worker_last_cycle_timestamp{job}`; alert when a job's last cycle is older than 5× its interval.
- Counters: `emails_sent_total`, `emails_failed_total`, `reminders_sent_total`, `reminders_failed_total`, `recurrence_generated_total`, `recurrence_failures_total`, `invitations_expired_total`, `retention_deleted_total{entity}`.
- Every log line includes `correlation_id` when the work originated from a request; worker-originated lines use a generated id.
- No email addresses, tokens, bodies or protected payloads in logs.

## 11.9 Worker test harness

`WorkerHarness.RunOnceAsync<TJob>()` runs one deterministic cycle with `MutableTimeProvider`. Tests cover:

- two workers over the same batch process each row once;
- a killed worker's lease expires and the next run completes the work;
- a cancelled reminder is not sent after cancellation commits;
- a duplicate occurrence is not inserted;
- a transient email failure schedules the next attempt and a permanent failure stops;
- retention purges only rows past the cutoff and in bounded batches.

# 12. TDD Test Strategy and Minimum Test Matrix

## 12.1 Non-negotiable test rules

1. **Test first.** A slice is written only after a failing test exists for its happy path, its authorization path and its most important failure path. The TDD plan for R2–R4 is expected to turn every row in this section into at least one failing test before implementation.
2. **Test behaviour, not implementation.** Assert HTTP status, stable `code`, response shape, persisted rows and side effects. Do not assert private method names or EF query shape unless the query is the guarantee (for example `VisibleTo`).
3. **Real PostgreSQL.** Integration tests use the existing `PostgresApiFixture` (Testcontainers + Respawn). Do not replace the database with an in-memory provider for authorization, constraints, `xmin`, partial indexes, `jsonb`, full-text search or `SKIP LOCKED` tests.
4. **Deterministic time.** Inject `MutableTimeProvider`. A test that depends on the real clock is a bug. No test may use `DateTime.UtcNow` or `DateTimeOffset.UtcNow`.
5. **One logical assertion per test.** A test may assert a response and the one row it must create. Multi-assert tests are allowed only when the assertions describe the same atomic outcome.
6. **No test pollution.** Respawn resets the database between tests; fixture seed data is created through domain methods or a test builder, not raw SQL unless the raw SQL is the scenario.
7. **Security tests are not optional.** Every route with an `{id}` has an IDOR test. Every state-changing route has an antiforgery test. Every workspace route has a role-matrix test.
8. **No secrets in test logs.** Captured logs are asserted not to contain passwords, tokens, emails or comment bodies for selected negative tests.
9. **OpenAPI is the route inventory.** The contract snapshot test fails when a route or documented status code changes without an explicit snapshot update.
10. **A flaky test is a failing test.** Retries are not used to hide race conditions; the race is fixed or the test is made deterministic.

## 12.2 Test projects and fixtures

| Project | Purpose | Existing / new |
| --- | --- | --- |
| `tests/Unit` | Pure domain rules, recurrence calculation, permission table, token protection, CSV escaping. | Existing; expand. |
| `tests/Integration` | Endpoint behaviour against PostgreSQL, authorization, side effects, workers, migrations. | Existing; expand. |
| `tests/Architecture` | Assembly and source rules (AT-01…AT-15). | Existing; expand. |
| `tests/E2E` | Seeded demo journeys across modules; smoke only. | Existing; expand. |
| `tests/Contracts` | OpenAPI snapshot and client-shape checks. | May live under `tests/Integration/Contracts`. |

Shared fixtures:

| Fixture / helper | Contract |
| --- | --- |
| `PostgresApiFixture` | One container per collection; Respawn reset; applies migrations. |
| `TodoTestBase` | Authenticated client helpers, seeded users/workspaces. |
| `MutableTimeProvider` | Settable UTC now; advances manually. |
| `CapturingIdentityEmailSender` | R1 identity mail assertions. |
| `CapturingEmailQueue` | New `email_deliveries` assertions without a provider. |
| `FakeEmailProvider` | Configurable success, transient failure, permanent failure, duplicate idempotency key. |
| `WorkerHarness` | Runs one worker cycle with a fixed clock and a named worker identity. |
| `TestDataBuilder` | Creates users, workspaces, todos, comments, tags, reminders and rules through domain methods. |
| `AntiforgeryClient` | Fetches the token, attaches the header, and can deliberately omit it. |

## 12.3 Cross-cutting suites

| Suite | ID | Mandatory coverage |
| --- | --- | --- |
| Authorization matrix | CT-AUTHZ | For each workspace route, call as Owner, Admin, Member, Guest, non-member and PlatformAdministrator non-member. Assert `200/204`, `403` or `404` exactly as §8. |
| IDOR | CT-IDOR | Two tenants; every `{id}` route; foreign id yields `404`; no foreign data in the body; audit/notification ids included. |
| Antiforgery | CT-CSRF | Enumerate every state-changing route from OpenAPI; missing/invalid token → `400 antiforgery_invalid`; Anon allow-list → not this code. |
| Concurrency | CT-CONC | Two clients read the same ETag; first write wins; second gets `409 concurrency_conflict` and a current ETag/body. Idempotent transitions return success. |
| Idempotency | CT-IDEM | Same `Idempotency-Key` and body returns the stored response; different body → `409 idempotency_key_reused`; natural unique keys prevent duplicates. |
| Transaction atomicity | CT-TX | Force a failure after the side-effect writer adds rows; the todo/comment/invitation and its activity/audit/notification rows all roll back. |
| Time and DST | CT-TIME | Golden recurrence cases; month-end; leap day; spring-forward gap; fall-back ambiguity; user-zone day boundaries. |
| Paging and sorting | CT-PAGE | `pageSize=101` → `400`; default 25; stable order with duplicate sort values because of `id` tiebreaker; empty page shape. |
| Soft delete | CT-SOFT | Deleted rows disappear from lists; restore works within retention; `IgnoreQueryFilters` is limited to the allow-list. |
| Secrets | CT-SECRET | A failing login, invitation, comment and admin action never log or return a password, token, email body, comment body or protected payload. |
| Contract | CT-OPENAPI | Snapshot matches routes, request schemas, status codes and error codes; every route has auth metadata and an operation id. |
| Performance smoke | CT-PERF | Seeded 10k todos / 50 members; p95 budgets in §12.8 on CI performance profile. |

## 12.4 Architecture tests

| ID | Rule | Status |
| --- | --- | --- |
| AT-01 | A feature slice does not depend on another feature slice. | Existing. |
| AT-02 | `Common`, `Domain`, `Services`, `Infrastructure` do not depend on `Features`. | Existing. |
| AT-03 | `Domain` does not depend on EF Core, ASP.NET Core or `Infrastructure`. | Existing. |
| AT-04 | Every `/api/` endpoint declares authorization or `AllowAnonymous`. | Existing. |
| AT-05 | API source does not use `DateTime.Now`, `DateTime.UtcNow` or `DateTimeOffset.UtcNow`. | Existing. |
| AT-06 | Request types do not accept actor/owner/user identity. Extend the scan from Todos to Identity, Workspaces, Collaboration, Organization, Scheduling, Notifications, Reporting and Admin. | Existing; extend. |
| AT-07 | `IgnoreQueryFilters()` appears only in the allow-listed slices of §5.11. | Existing; update allow-list. |
| AT-08 | Domain and Identity entities do not expose public setters. | Existing. |
| AT-09 | DI provider validates without constructor cycles. | Existing. |
| AT-10 | Every state-changing authenticated route has an antiforgery filter or an explicit `ValidateRequestAsync` call. | New. |
| AT-11 | No slice calls `SaveChangesAsync` more than once, and writers do not call it at all. | New source scan; code review backs it. |
| AT-12 | Raw SQL is allow-listed to cascade deletes, worker claiming, reporting aggregates and retention. | New source scan on `FromSql`/`ExecuteSql`. |
| AT-13 | Every list slice references `VisibleTo`, `IWorkspaceAccess` or an explicit membership check. | New source scan plus review; a false positive is fixed by an explicit helper, not by weakening the rule. |
| AT-14 | No logging call passes a known sensitive field (`password`, `token`, `protectedPayload`, `body` for comments/email). | New source scan. |
| AT-15 | The EF model snapshot and migrations are in sync; no pending model changes. | New CI check (`dotnet ef migrations has-pending-model-changes`). |

## 12.5 Baseline tests applied to every slice

These rows are not repeated for every slice below; they are mandatory for all of them.

| Test | Given | Then |
| --- | --- | --- |
| Happy path | A valid request by an authorized caller. | Expected status, body, `Location`/`ETag`, and exactly the expected rows. |
| Unauthenticated | No cookie. | `401 unauthenticated`; no rows written. |
| Hidden resource | A foreign id or a non-member workspace id. | `404 not_found` (or module code); body does not contain the resource. |
| Visible but forbidden | A visible resource and a role without the operation. | `403 permission_denied`; no rows written. |
| Validation | Missing/oversize/invalid field. | `400 validation_failed` with the field key; no rows written. |
| Antiforgery | State-changing route without `X-XSRF-TOKEN`. | `400 antiforgery_invalid`; handler not executed. |
| Side effect | A successful mutation that must write activity/audit/notification. | Side-effect row exists in the same transaction; a forced failure leaves neither. |
| Idempotent repeat | The same request is sent twice where the slice is idempotent. | Second response is success; no duplicate row or notification. |
| Concurrency | Where the slice uses `If-Match`. | Missing → `428 precondition_required`; stale → `409 concurrency_conflict`. |
| Pagination | A list with more rows than a page. | Stable pages, `total`/`totalPages`, `pageSize` limit enforced. |

## 12.6 Identity and account tests

| ID | Level | Scenario | Expected |
| --- | --- | --- | --- |
| T-IAM-001 | Integration | Register a new email. | `201`; user `Active`, email unconfirmed; `StandardUser`; one confirmation email queued; audit row. |
| T-IAM-002 | Integration | Register an existing email. | `409 email_already_registered`; no new user; timing work still performed. |
| T-IAM-003 | Integration | Register with `invitationToken` for the invited email. | `201`; invitation context preserved; no membership yet; accepting later creates membership. |
| T-IAM-004 | Integration | Confirm email with valid, expired and reused token. | `204`, `410 token_expired`, `204` idempotent. |
| T-IAM-005 | Integration | Resend for unknown, confirmed and unconfirmed email. | Always `202`; only unconfirmed gets a new queued email; rate limit after 3/hour. |
| T-IAM-006 | Integration | Login success, wrong password, locked account. | `200` + session; `401 invalid_credentials`; `403 account_locked` + `Retry-After`. |
| T-IAM-007 | Integration | Login with MFA required, correct code, wrong code. | `MfaRequired`; `200` + session; `401 invalid_code`. |
| T-IAM-008 | Integration | Recovery code used twice. | First login succeeds; second `401 invalid_code`; audit `RecoveryCodeUsed` once. |
| T-IAM-009 | Integration | Change password. | Other sessions revoked; current session valid; security stamp rotated; audit + mandatory email. |
| T-IAM-010 | Integration | Request and complete password reset. | Always `202` for request; reset revokes all sessions; audit; mandatory email; expired token `410`. |
| T-IAM-011 | Integration | MFA setup then enable with valid/invalid code. | Setup returns key once; enable returns 10 recovery codes; invalid `400`; disable requires code. |
| T-IAM-012 | Integration | Change email. | Old email remains active until confirmation; new address receives token; confirmation updates login email and revokes other sessions. |
| T-IAM-013 | Integration | List and revoke sessions. | Own sessions only; foreign id `404`; revoked session fails the next request; current session can be revoked. |
| T-IAM-014 | Integration | Delete account while owning a workspace. | `409 owns_workspaces`; no status change. |
| T-IAM-015 | Integration | Delete account with no owned workspace. | `202`; status `PendingDeletion`; sessions revoked; cancellation restores `Active`. |
| T-IAM-016 | Integration | Admin disables a user and the user retries. | Sessions revoked; next request `401`; login `401`; audit with reason. |
| T-IAM-017 | Integration | Admin disables the last PlatformAdministrator or self. | `409 admin_guard`; no change. |
| T-IAM-018 | Integration | Admin assigns roles without MFA. | `403 mfa_required_for_role`; no change. |
| T-IAM-019 | Integration | External login link/unlink and last-method removal. | Link `204`; unlink last method `409 last_login_method`. |
| T-IAM-020 | Unit | Token protector round-trip and tamper. | Valid payload returns; tampered/expired payload fails safely. |

## 12.7 Todo tests

| ID | Level | Scenario | Expected |
| --- | --- | --- | --- |
| T-TODO-001 | Integration | Create personal todo with defaults. | `201`; `Pending`; owner caller; activity `TodoCreated`; `Location`/ETag. |
| T-TODO-002 | Integration | Create workspace todo as Member, Guest, non-member. | `201`; `403`; `404`; archived workspace `409 workspace_archived`. |
| T-TODO-003 | Integration | Create with a personal category on a workspace todo. | `400 category_scope_mismatch` (or `404` if hidden); no row. |
| T-TODO-004 | Integration | Get/list another user's personal todo. | `404`; list omits it. |
| T-TODO-005 | Integration | Guest lists workspace todos. | Only assigned todos; unassigned todo `404` on direct get. |
| T-TODO-006 | Integration | Update with merge-patch, clear description, change due date. | Fields update; `TodoUpdated` with changed names; reminder hooks called in R3. |
| T-TODO-007 | Integration | Update with stale `If-Match`. | `409 concurrency_conflict`; current ETag returned; no change. |
| T-TODO-008 | Integration | Set status `Completed` through update. | `400 use_complete_endpoint`; no change. |
| T-TODO-009 | Integration | Complete twice, reopen twice. | First changes; second `200`; exactly one activity and one notification set. |
| T-TODO-010 | Integration | Delete, restore, restore after 30 days. | Delete `204`; restore `200`; expired `410 retention_expired`. |
| T-TODO-011 | Integration | Archive and unarchive; mutate archived. | Archive/unarchive idempotent; mutations `409 todo_archived`; reminders skipped. |
| T-TODO-012 | Integration | GetTodos combined filters and multi-sort. | Correct subset; `tagMode=all`; stable order; page size limit. |
| T-TODO-013 | Integration | Search `q` with quoted/web operators. | `websearch_to_tsquery` semantics; no SQL error; escaped input. |
| T-TODO-014 | Integration | Bulk update 3 visible and 1 hidden id. | Whole request `404`; no writes. Mixed personal/workspace `400 mixed_scope`. |
| T-TODO-015 | Integration | Reorder subtasks with missing/duplicate/extra ids. | `400 ids_mismatch`; no order change. |
| T-TODO-016 | Integration | Complete all subtasks. | Parent remains `Pending`; progress reports 100%. |
| T-TODO-017 | Unit | Sort order calculation after delete/reorder. | Gaps allowed; `1024 * position`; max 100. |

## 12.8 Workspace, member and invitation tests

| ID | Level | Scenario | Expected |
| --- | --- | --- | --- |
| T-WS-001 | Integration | Create workspace. | `201`; one Owner member; audit; `myRole=Owner`; limit at 20. |
| T-WS-002 | Integration | Get/list as member, non-member, Guest. | Member `200`; non-member `404`; Guest `404` for workspace route. |
| T-WS-003 | Integration | Update as Owner/Admin/Member. | Owner/Admin `200`; Member `403`; stale ETag `409`. |
| T-WS-004 | Integration | Archive as Owner; mutate archived workspace. | `200`; all mutations except delete denied; reads still work. |
| T-WS-005 | Integration | Delete with wrong/right `confirmName`. | `400 confirmation_mismatch`; correct `204`; cascade done in one transaction. |
| T-WS-006 | Integration | Delete workspace with 50k todos. | Completes within budget; no partial cascade; test records duration. |
| T-WS-007 | Integration | Transfer ownership to Guest, non-member, self, valid Member. | `409` for the first three; valid transfer leaves exactly one Owner and old Owner Admin. |
| T-WS-008 | Integration | Invite existing member, pending duplicate, Owner role, Admin invites Admin. | `409 duplicate_membership`, `409 invitation_already_pending`, `400 invalid_role`, `403`. |
| T-WS-009 | Integration | Invite then inspect email queue. | One encrypted delivery; raw token only in payload; no token in response. |
| T-WS-010 | Integration | Accept with wrong email, expired, cancelled, already accepted. | `403 email_mismatch`, `410 invitation_expired`, `410 invitation_unavailable`, `200` idempotent. |
| T-WS-011 | Integration | Two concurrent accepts. | Exactly one membership; the other returns `200` or the defined conflict; no duplicate. |
| T-WS-012 | Integration | Reject, cancel, resend. | Status transitions correct; resend rotates token and invalidates the old one. |
| T-WS-013 | Integration | Change role as Owner/Admin, target Owner/self/Admin. | Allowed/`409 final_owner`/`409 admin_guard`/`403` as specified. |
| T-WS-014 | Integration | Remove member. | Assignments unassigned, watchers removed, reminders cancelled, notification sent; authored data remains. |
| T-WS-015 | Integration | Leave as Owner and as Member. | `409 owner_must_transfer`; Member `204`; Owner/Admin notified. |
| T-WS-016 | Integration | Role matrix for every workspace route. | §8.3 table exactly. |
| T-WS-017 | Integration | Expire invitations worker. | Only `Pending` past expiry become `Expired`; repeat is a no-op. |
| T-WS-018 | Unit | `RolePermissions.Has` for every role/permission pair. | Matches §4.4 and §8.3. |

## 12.9 Collaboration tests

| ID | Level | Scenario | Expected |
| --- | --- | --- | --- |
| T-COL-001 | Integration | Assign an active member; duplicate; max 10; Guest assignee. | `201`, `409 already_assigned`, `409 too_many_assignees`, `201`; activity and notification. |
| T-COL-002 | Integration | Assign a non-member or on a personal todo. | `409 assignee_not_member`; `400 personal_todo_not_assignable`. |
| T-COL-003 | Integration | Remove an assignment twice. | `204` both; one `TodoUnassigned` and one notification. |
| T-COL-004 | Integration | Guest views assigned feed and an unassigned todo. | Assigned listed; unassigned `404`. |
| T-COL-005 | Integration | Add comment with mentions. | `201`; mention rows; `Mention` wins over `CommentAdded`; author not notified. |
| T-COL-006 | Integration | Mention a non-member or a Guest not assigned. | `400 invalid_mention`; no comment. |
| T-COL-007 | Integration | Edit comment as author, moderator, other member. | `200`, `200`, `403`; revision row on edit; only new mentions notified. |
| T-COL-008 | Integration | Delete comment twice. | Soft-deleted; `204` both; hidden from list; one activity. |
| T-COL-009 | Integration | Activity order and safe data. | Oldest first; no comment bodies/emails in `data`; hidden todo `404`. |
| T-COL-010 | Integration | Watch/unwatch and complete todo. | Watcher gets `TaskCompleted`; actor does not; watch is idempotent. |

## 12.10 Organization tests

| ID | Level | Scenario | Expected |
| --- | --- | --- | --- |
| T-ORG-001 | Integration | Create personal and workspace category/tag. | `201`; scope correct; duplicate case-insensitive `409`. |
| T-ORG-002 | Integration | Create at limit. | `409 category_limit_reached` / `tag_limit_reached`. |
| T-ORG-003 | Integration | Update scope or name. | `400 scope_immutable`; duplicate `409`; valid `200` with ETag. |
| T-ORG-004 | Integration | Delete category/tag. | Category clears `todo_items.category_id`; tag removes `todo_tags`; idempotent `204`. |
| T-ORG-005 | Integration | Assign tag across scopes. | `409 tag_scope_mismatch`; no row. |
| T-ORG-006 | Integration | Assign >20 tags. | `409 too_many_tags`; no partial assignment. |
| T-ORG-007 | Integration | Filter by category and tag any/all. | Correct subsets; hidden category/tag `404`. |

## 12.11 Scheduling tests

| ID | Level | Scenario | Expected |
| --- | --- | --- | --- |
| T-SCH-001 | Unit | Daily/weekly/monthly/yearly occurrence calculation. | Matches §9.4 for the first 20 occurrences. |
| T-SCH-002 | Unit | DST gap and overlap in four zones. | Gap shifts forward; overlap earlier; no duplicate/missing local slot. |
| T-SCH-003 | Unit | Month-end and leap day. | Clamp to last day; 29 Feb → 28 Feb. |
| T-SCH-004 | Integration | Create recurrence with invalid zone, missing weekdays, both ends. | `400 invalid_time_zone`, `400 invalid_recurrence`; no row. |
| T-SCH-005 | Integration | Generate due occurrences twice. | One todo per occurrence; `ux_todo_occurrence` prevents duplicates. |
| T-SCH-006 | Integration | AfterCompletion rule. | No next occurrence until the current one completes; completion sets the next. |
| T-SCH-007 | Integration | Stop/pause/resume recurrence. | Idempotent `204`; no future occurrence; generated todos remain. |
| T-SCH-008 | Integration | Create absolute and BeforeDue reminders. | Correct `remind_at`; past `400 reminder_in_past`; due-date requirement. |
| T-SCH-009 | Integration | Create duplicate reminder and >10 limit. | `409 reminder_exists`; `409 too_many_reminders`. |
| T-SCH-010 | Integration | Update/delete a reminder; worker races deletion. | Update only while `Scheduled`; after delete commits, worker sends nothing. |
| T-SCH-011 | Integration | Complete/delete/archive todo with reminders. | Reminders skipped; reopen/restore reinstate; archived workspace cancels. |
| T-SCH-012 | Integration | Recurrence copy rules. | Copies title/description/priority/category/workspace/owner; no assignees/reminders. |

## 12.12 Notification and email tests

| ID | Level | Scenario | Expected |
| --- | --- | --- | --- |
| T-NOT-001 | Integration | Writer with in-app/email enabled and disabled. | Correct rows; mandatory category ignores preference. |
| T-NOT-002 | Integration | Duplicate source key. | One notification; no duplicate email. |
| T-NOT-003 | Integration | Inbox paging, unread filter, unread count. | Own rows only; count matches; uses the unread index. |
| T-NOT-004 | Integration | Mark one/all read; foreign id. | `204` idempotent; foreign `404`. |
| T-NOT-005 | Integration | Preferences update mandatory category. | `400 mandatory_notification`; unknown `400 unknown_category`. |
| T-NOT-006 | Integration | Email worker success. | `Sent`, payload cleared, provider idempotency key uses delivery id. |
| T-NOT-007 | Integration | Transient failure and retry schedule. | `RetryScheduled` with next attempt; eventually `Sent`. |
| T-NOT-008 | Integration | Permanent failure after max attempts. | `Failed`, sanitized error, metric, no payload. |
| T-NOT-009 | Integration | Two workers claim the same row. | One sends; the other sees no row (`SKIP LOCKED`). |
| T-NOT-010 | Unit | Template rendering with locale fallback and escaping. | User text is HTML-escaped; missing locale falls back to `en`. |

## 12.13 Reporting tests

| ID | Level | Scenario | Expected |
| --- | --- | --- | --- |
| T-REP-001 | Integration | Personal dashboard with seeded mixed data. | Totals match; personal scope excludes workspace; `scope=all` includes assigned workspace todos. |
| T-REP-002 | Integration | Due-today/week boundaries in a non-UTC zone. | Counts use the user's zone, not UTC. |
| T-REP-003 | Integration | Trends range and empty buckets. | Ascending points; zeros for empty days; span >366 `400 range_too_large`. |
| T-REP-004 | Integration | Workspace dashboard as Member/Guest. | `403`; non-member `404`; totals exclude personal todos. |
| T-REP-005 | Integration | Member summary includes zero-task member. | Zero row present; no personal data/email. |
| T-REP-006 | Integration | CSV escaping and formula injection. | RFC 4180 quoting; `=`, `+`, `-`, `@` prefixed with `'`; UTF-8 BOM. |
| T-REP-007 | Integration | Export above 50k rows. | `413 export_too_large` before streaming; no partial file. |
| T-REP-008 | Integration | Export authorization. | Personal self only; workspace requires `ReportsExport`; non-member `404`. |
| T-REP-009 | Performance | Dashboard/trends on seeded 10k todos. | p95 within §12.8; query plan uses intended index. |

## 12.14 Admin and audit tests

| ID | Level | Scenario | Expected |
| --- | --- | --- | --- |
| T-ADM-001 | Integration | Search as StandardUser, Support, Platform. | `403`, `200`, `200`; safe fields only. |
| T-ADM-002 | Integration | Search with wildcard characters in `q`. | Literal search; no wildcard injection; escaped `ILIKE`. |
| T-ADM-003 | Integration | Disable user. | Sessions revoked; status disabled; audit before/after; notification. |
| T-ADM-004 | Integration | Disable self/last admin/already disabled. | `409 admin_guard` twice; `204` idempotent for already disabled. |
| T-ADM-005 | Integration | Reactivate pending-deletion/non-disabled user. | `409 admin_guard`; `204` for already active. |
| T-ADM-006 | Integration | Assign roles with escalation, self-change, last admin removal. | `409 privilege_escalation`, `409 admin_guard`; no change. |
| T-ADM-007 | Integration | Admin write without MFA. | `403 mfa_required_for_role`; no change. |
| T-AUD-001 | Integration | Every audited slice writes exactly one event. | Event type, actor, subject, correlation id; no secret in `data`. |
| T-AUD-002 | Integration | Audit read filters and paging. | Newest first; Support/Platform only; workspace audit separate. |
| T-AUD-003 | Integration | Workspace audit authorization. | Owner/Admin `200`; Member `403`; non-member `404`. |
| T-AUD-004 | Integration | Audit retention job. | Only rows older than 365 days are deleted; batch bounded. |
| T-AUD-005 | Integration | Application role cannot update/delete audit. | Permission denied at the database level. |

## 12.15 Worker tests

| ID | Level | Scenario | Expected |
| --- | --- | --- | --- |
| T-WRK-001 | Integration | Two `GenerateRecurringTodos` workers, same due rule. | One todo per occurrence; no duplicate. |
| T-WRK-002 | Integration | Worker dies after claim, lease expires. | A later run completes the work. |
| T-WRK-003 | Integration | Recurrence rule failure. | `last_error` set, other rules continue, metric increments. |
| T-WRK-004 | Integration | Reminder due and cancelled concurrently. | Cancellation commits first → no notification; otherwise exactly one. |
| T-WRK-005 | Integration | Email transient/permanent failure. | Retry ladder; `Failed` after max; sanitized error. |
| T-WRK-006 | Integration | Retention cleanup. | Correct cutoffs; children before parents; batches commit. |
| T-WRK-007 | Integration | Worker role composition. | `Hosting:Role=worker` does not map HTTP endpoints; `api` does not start jobs. |
| T-WRK-008 | Unit | Backoff schedule and lease time. | Exact next-attempt times from §11.3. |

## 12.16 Performance and load tests

| Scenario | Dataset | Budget |
| --- | --- | --- |
| `GET /todos` with filters and one page | 100k todos, 50k for one workspace | p95 < 500 ms |
| `GET /todos/{id}` with tags/assignees/subtasks | 100k todos | p95 < 200 ms |
| `GET /dashboard` personal | 100k todos, 365 days | p95 < 500 ms |
| `GET /workspaces/{id}/dashboard` | 50k workspace todos | p95 < 700 ms |
| `GET /workspaces/{id}/reports/member-summary` | 50 members, 50k todos | p95 < 800 ms |
| CSV export 50k rows | 50k todos | < 10 s and bounded memory |
| `POST /todos` | 100 concurrent writers | p95 < 700 ms, no deadlock |
| Recurrence generation | 1,000 due rules | one cycle < 60 s, no duplicates |

If a budget is missed, follow the escalation in §10.9 and §14 (index → materialised view → read replica). Do not silently raise the budget.

## 12.17 Definition of done for a slice

A slice is done only when:

1. Its tests exist and failed before implementation.
2. It uses the shared authorization path and passes CT-AUTHZ and CT-IDOR.
3. It passes CT-CSRF if state-changing.
4. Its side effects are in the same transaction and are tested by CT-TX.
5. Its idempotency/concurrency row in §9 is tested.
6. Its logs contain no forbidden data (CT-SECRET).
7. Its OpenAPI entry and the snapshot are updated.
8. Its requirement rows in Appendix D are marked with the release and coverage.
9. Architecture tests AT-01…AT-15 pass.
10. The release gate in Appendix C is satisfied.

# 13. Migration, Rollout and Observability

## 13.1 Migration principles

1. **Expand first, contract later.** Every schema change in this document is additive in its release. Dropping a column, tightening a nullable column or removing an R1 feature is a later release after the code no longer uses it.
2. **One logical change per migration.** Table creation, index creation and backfill are separate migrations where locking differs.
3. **No destructive migration in the same release as its feature.** A feature is enabled only after the additive schema is live.
4. **Concurrent indexes for large tables.** `CREATE INDEX CONCURRENTLY` cannot run inside a transaction; the migration for those indexes is marked non-transactional.
5. **Foreign keys are added `NOT VALID`, validated after backfill.** This avoids a full-table lock while the data is being repaired.
6. **Backfills are batched** (for example 10,000 rows) with a stable key and a progress log; a rerun resumes safely.
7. **Every migration has a rollback statement.** If the rollback is not safe (for example a data backfill), the release is forward-only and the code is rolled back first.
8. **The EF model snapshot is committed** and AT-15 prevents drift.

## 13.2 Migration sequence

The identifiers below are logical; the actual EF migration names include a timestamp.

| ID | Release | Migration | Lock / method | Depends on |
| --- | --- | --- | --- | --- |
| M-01 | R2 | Add Identity extension columns to `asp_net_users`; seed global roles. | `ALTER TABLE ... ADD COLUMN` with defaults; role seed is idempotent. | R1 |
| M-02 | R2 | Create `security_audit_events` and indexes; grant insert-only privileges to the app role. | `CREATE TABLE`; grants. | M-01 |
| M-03 | R2 | Create `workspaces`, `workspace_members`, `workspace_invitations`, `workspace_audit_events`. | `CREATE TABLE`; unique partial indexes. | M-01 |
| M-04 | R2 | Create `categories`, `tags`, `todo_tags`; add `fk_todo_category` as `NOT VALID`. | `CREATE TABLE`; FK `NOT VALID`. | M-03 |
| M-05 | R2 | Add `todo_items` recurrence columns (nullable), `subtasks`, and workspace/category FKs as `NOT VALID`; backfill `workspace_id` where valid. Validation is deferred to M-11 so a dirty prototype row cannot block R2. | Batched backfill; concurrent indexes. | M-03, M-04 |
| M-06 | R2 | Create collaboration tables and indexes. | `CREATE TABLE`; partial indexes. | M-05 |
| M-07 | R3 | Create `recurrence_rules`, `scheduled_occurrences`, `reminders`; add `fk_todo_rule`; backfill nothing. | `CREATE TABLE`; FK `NOT VALID` then validate. | M-05 |
| M-08 | R2 | Create `notifications`, `notification_preferences`, `email_deliveries`, `idempotency_keys`. | `CREATE TABLE`; indexes. | M-01 |
| M-09 | R4 | Reporting indexes only: covering indexes for dashboard/trend/member queries. | `CREATE INDEX CONCURRENTLY`. | M-05, M-06 |
| M-10 | R2 | Backfill `display_name` from email local-part where empty. Keep the default until the R4 contract migration. | Batched update. | M-01 |
| M-11 | R4 | Validate remaining FKs and constraints (`fk_todo_workspace`, `fk_todo_category`, `fk_todo_rule`); add missing check constraints; drop the `display_name` default. | `VALIDATE CONSTRAINT`; `ALTER COLUMN DROP DEFAULT`. | M-05, M-07, M-10 |
| M-12 | R4 | Retention/cleanup helper indexes (soft-deleted todos, terminal email, read notifications). | Concurrent indexes. | M-05, M-08 |

### 13.2.1 Backfill: `asp_net_users.display_name`

```sql
-- Batched; repeat until 0 rows.
WITH batch AS (
  SELECT id FROM app.asp_net_users
  WHERE display_name = ''
  ORDER BY id
  LIMIT 10000
  FOR UPDATE SKIP LOCKED)
UPDATE app.asp_net_users u
SET display_name = left(split_part(coalesce(u.email, u.user_name, 'User'), '@', 1), 100),
    updated_at = now()
FROM batch WHERE u.id = batch.id
RETURNING u.id;
```

The value is trimmed, capped at 100, and never contains an email domain. A second migration drops the empty-string default once all rows are backfilled.

### 13.2.2 Backfill: workspace ownership consistency

R3 does not create workspaces; R2 does. If a pre-release environment has workspace rows from a prototype, the migration repairs them before `ux_wm_one_owner` is validated:

1. Find workspaces with no active Owner member.
2. Insert an Owner member from `workspaces.owner_user_id`.
3. Find workspaces with more than one active Owner and keep the one matching `owner_user_id`, demoting the others to Admin.
4. Log counts and workspace ids (ids only, no emails).
5. Validate the unique index; abort the release if any row remains inconsistent.

### 13.2.3 Migration test requirements

- Apply from an empty database; apply from a production-like R1 snapshot.
- Apply twice: the second run is a no-op.
- Run the backfill with a forced failure midway, then rerun; no duplicates.
- Assert the final schema matches the EF snapshot.
- Assert the app role cannot update/delete audit tables.
- Assert `ux_wm_one_owner`, `ux_wm_active`, `ux_wi_pending`, `ux_todo_occurrence`, `ux_rem_dedupe` and `ux_notif_dedupe` reject duplicates.
- Measure lock duration on a 1M-row `todo_items` table; a table rewrite is a release blocker.

## 13.3 Deployment and feature flags

| Flag | Default | Purpose | Removal |
| --- | --- | --- | --- |
| `Features:Workspaces` | off in production until R2 gate | Enables workspace routes and workspace-scoped todo creation. | After R2 exit criteria. |
| `Features:Collaboration` | off | Enables assignment, comments, activity, watchers. | After R2 exit criteria. |
| `Features:Organization` | off | Enables categories/tags and filters. | After R2 exit criteria. |
| `Features:AuditWrites` | on in R2 | Writes audit rows even if read API is off. | Never; it is the audit guarantee. |
| `Features:Notifications` | off | Enables notification writer, inbox, preferences and email queue. | After R2. |
| `Features:Scheduling` | off | Enables recurrence and reminders plus workers. | After R3. |
| `Features:Reporting` | off | Enables dashboards, trends, summaries and CSV. | After R4. |
| `Features:Admin` | off | Enables admin routes and audit read. | After R4. |
| `Features:Passkeys` | off | Reserved; no routes until OD-08 is closed. | Keep off in this plan. |
| `Features:PdfExport` | off | Enables PDF export after a library decision. | Keep off in this plan. |
| `Features:PhoneVerification` | off | Reserved for an approved SMS provider. | Keep off in this plan. |

Rules:

- A disabled flag hides its routes (`404`) or returns `503 feature_disabled` consistently; it must not half-enable a write path.
- Schema is always deployed before the flag is enabled.
- Enabling a flag is a separate change with a rollback switch.
- Workers start only when their feature flag is on.

## 13.4 Rollout sequence

### R2 — collaboration foundation

1. **Pre-deploy:** take a backup; verify restore in staging; run migration dry-run on an R1 snapshot; record row counts.
2. **Deploy M-01…M-06, M-08 and M-10** with all new flags off.
3. **Deploy code** with flags off; R1 routes and sessions must still work. Run R1 regression suite.
4. **Backfill** `display_name`; record FK validity without enforcing it (validation is M-11 in R4); verify audit write on a canary account.
5. **Enable `Features:Workspaces`** for internal users; create a workspace, invite a user, accept, transfer ownership.
6. **Enable `Features:Collaboration`, `Features:Organization` and `Features:Notifications`**; run the R2 demo script, including in-app notifications and invitation email.
7. **Start the worker role** with `ProcessEmailQueue` and `ExpireInvitations`; run one cycle manually; verify leases and metrics.
8. **Retrofit R1 slices** to `VisibleTo`/`GetAsync`; run CT-AUTHZ and CT-IDOR. This is a release gate, not a follow-up.
9. **Monitor** for 48 h; then enable for all users.

### R3 — external providers and scheduling

1. Deploy M-07 with flags off.
2. Deploy the recurrence calculator and scheduling slices behind `Features:Scheduling`; run the golden DST suite.
3. Start the worker role with `GenerateRecurringTodos` and `ProcessReminders`; run one cycle manually; verify leases and duplicate prevention.
4. Enable external providers one at a time (`Google`, then `Microsoft`); verify state validation, linking and unlinking.
5. Enable scheduling for internal users; create a recurrence and a reminder; confirm exactly one occurrence and one reminder.
6. Enable for all users after 48 h.

### R4 — reporting and administration

1. Deploy M-09, M-11 and M-12; create indexes concurrently during a low-traffic window. M-10 is already complete from R2.
2. Enable reporting for Owner/Admin only; compare dashboard counts with SQL spot checks.
3. Enable CSV export with rate limiting; verify formula escaping.
4. Enable admin routes for a named PlatformAdministrator with MFA; test search, disable, reactivate, role assignment.
5. Enable audit read for Support/Platform; verify retention job.
6. Enable account purge only after the workspace-ownership precondition is verified.
7. PDF/phone/passkeys remain off unless their decision is closed.

### R5 — hardening (outside this implementation plan)

- Load tests at the agreed workload; tune indexes and worker batch sizes.
- Backup/restore drill; incident runbooks.
- Security review and penetration test.
- Observability dashboards and alert routing.

## 13.5 Rollback

| Change | Rollback |
| --- | --- |
| Code defect in a new slice | Disable its feature flag; routes return `503 feature_disabled` or disappear. |
| R1 regression after retrofit | Revert the retrofit PR; the old `GetAccess` path is still present until the flag is proven. Keep both paths only for the rollout window. |
| Migration with a backfill bug | Stop the backfill; fix forward with an idempotent migration. Do not restore the database for a non-destructive additive migration. |
| Migration with a schema bug | Revert the code, then apply the documented down migration only if it does not lose data. Never drop a table that has been written in production without a backup. |
| Worker defect | Set the worker role to `api` or stop the worker deployment; reminders/emails remain queued and are processed after the fix. |
| Email provider outage | Deliveries stay `Queued`/`RetryScheduled`; no data loss. |
| Admin misconfiguration | Disable `Features:Admin`; all admin routes return `503`; existing sessions remain valid. |

The release is not complete until a rollback rehearsal has been run in staging for the R2 feature flags and the R3 worker deployment.

## 13.6 Observability

### 13.6.1 Logs

- Structured JSON; one event per request and per worker item.
- Fields: `timestamp`, `level`, `service`, `role`, `route`, `method`, `status`, `duration_ms`, `user_id` (hashed or internal id, never email), `workspace_id` (internal id), `correlation_id`, `trace_id`, `error_code`.
- Do **not** log: passwords, password hashes, tokens, recovery codes, invitation tokens, protected payloads, email bodies, comment bodies, full IP addresses in message text, cookies, or `Authorization` headers.
- Validation failures log the field names and error codes, not the submitted values.
- Admin audit reads log the filter type, not the raw email query.

### 13.6.2 Metrics

| Metric | Type | Labels | Alert |
| --- | --- | --- | --- |
| `http_requests_total` | counter | route, method, status | 5xx rate > 1% for 5 min |
| `http_request_duration_seconds` | histogram | route, method | p95 > budget for 10 min |
| `auth_failures_total` | counter | reason | spike > 5× baseline |
| `account_lockouts_total` | counter | — | spike > 5× baseline |
| `invitations_sent_total` | counter | — | — |
| `notifications_created_total` | counter | category | — |
| `emails_sent_total` | counter | template | — |
| `emails_failed_total` | counter | template, reason | any permanent failure |
| `email_queue_depth` | gauge | status | > 1,000 for 10 min |
| `reminders_due_backlog` | gauge | — | > 500 for 10 min |
| `reminders_sent_total` | counter | — | — |
| `recurrence_generated_total` | counter | — | — |
| `recurrence_failures_total` | counter | reason | > 0 for 15 min |
| `worker_last_cycle_timestamp` | gauge | job | older than 5× interval |
| `workspace_delete_duration_seconds` | histogram | — | p95 > 10 s |
| `report_duration_seconds` | histogram | report | p95 > budget |
| `export_rows_total` | counter | type | > 50k rejected |
| `antiforgery_failures_total` | counter | route | spike |
| `idor_404_total` | counter | route | informational |
| `audit_write_failures_total` | counter | — | **any** failure is critical |
| `db_pool_saturated` | gauge | — | > 90% for 5 min |

### 13.6.3 Traces

- One HTTP span per request; child spans for database commands, email provider calls and worker items.
- The trace id equals `correlationId` and `X-Correlation-Id`.
- Database spans record the operation name and duration, not parameter values.
- Email spans record the delivery id, template key and attempt, not the address or body.
- Worker items use a new trace when they are not caused by a request; the delivery/reminder id is the correlation key.

### 13.6.4 Alerts

| Alert | Condition | Runbook |
| --- | --- | --- |
| Audit write failure | any `audit_write_failures_total` increment | Stop admin writes; investigate DB permissions; audit is a security control. |
| Cross-tenant 200 | synthetic IDOR probe returns non-404 | Page on-call; disable the affected route flag. |
| Email backlog | `email_queue_depth > 1,000` for 10 min | Check provider, worker health, lease expiry. |
| Reminder backlog | `reminders_due_backlog > 500` for 10 min | Check worker role, DB locks, clock. |
| Recurrence failure | any failure for 15 min | Inspect `last_error`; pause the affected rule if needed. |
| 5xx spike | > 1% for 5 min | Check deploy, DB, correlation ids. |
| Slow report | p95 > budget for 10 min | Check query plan; escalate per §10.11. |
| Failed login spike | > 5× baseline | Check credential stuffing; rate-limit and block IPs at the edge. |
| Worker stale | no cycle for 5× interval | Restart worker; check lease and DB connectivity. |
| Disk/backup | backup age > 24 h | Follow the restore runbook. |

## 13.7 Operational runbook (summary)

1. **Before deploy:** confirm backup, migration dry-run, feature flags off, R1 regression green.
2. **Deploy schema:** run migrations as the migration role, not the app role.
3. **Deploy app:** health checks; verify `/health/ready` includes DB and required config.
4. **Canary:** one internal workspace; run the demo journey for the release.
5. **Enable:** internal users → all users; watch metrics for 48 h.
6. **Verify:** sample audit rows, email deliveries, reminder rows, report totals.
7. **Rollback trigger:** any cross-tenant response, audit write failure, 5xx spike, or R1 regression.
8. **Post-deploy:** update the release log and traceability matrix status.

## 13.8 Data seeding and reference data

| Data | Source | Notes |
| --- | --- | --- |
| Global roles | Migration M-01 | `StandardUser`, `SupportAdministrator`, `PlatformAdministrator`; idempotent. |
| First PlatformAdministrator | One-time bootstrap script or manual admin command | Not an HTTP route; logged and audited; MFA enrolment required before writes. |
| Notification defaults | Code, not table | Missing preferences merge defaults; no seed rows needed. |
| Template keys | Code/embedded resources | `workspace-invitation`, `confirm-email`, `reset-password`, `change-email`, `security-alert`, `task-assigned`, `comment-added`, `mention`, `reminder-due`, `member-removed`. |

No production seed includes real emails or passwords. Test fixtures are separate.

# 14. Risks, Open Decisions and Assumptions

## 14.1 Risks

| ID | Risk | Impact | Likelihood | Mitigation / trigger |
| --- | --- | --- | --- | --- |
| R-01 | Workspace delete cascades over a large todo set and holds locks. | Timeouts, blocked writes. | Medium | Batched set-based SQL; index `workspace_id`; measure 50k; alert `workspace_delete_duration_seconds`. |
| R-02 | DST or time-zone defects generate the wrong occurrence/reminder. | Missed or duplicate work; user trust. | Medium | NodaTime golden tests CT-TIME; `ux_todo_occurrence`; store `scheduled_occurrences`. |
| R-03 | A missing `VisibleTo` leaks another tenant's todos. | Security incident. | Low but severe | CT-AUTHZ/CT-IDOR; AT-13; synthetic IDOR probe; release blocker. |
| R-04 | Duplicate notifications or emails on retry. | User noise; provider reputation. | Medium | `ux_notif_dedupe`, `ux_rem_dedupe`, provider idempotency key, CT-IDEM. |
| R-05 | Worker starvation or lease expiry causes a backlog. | Late reminders/emails. | Medium | Leases, batch metrics, alert on backlog and stale cycle; scale worker replicas. |
| R-06 | Crash after an external email send but before `Sent` marks a duplicate. | Rare duplicate email. | Low | Provider idempotency key; documented window; manual suppression path. |
| R-07 | Admin privilege escalation or last-admin removal. | Lockout or compromise. | Low | `IGlobalRoleGuard`, self/last-admin guards, MFA, audit, CT-ADM. |
| R-08 | Dashboard queries exceed the p95 budget as data grows. | Slow UI; timeout. | Medium | Covering indexes; aggregate SQL; escalation to materialised view/read replica (no projection initially). |
| R-09 | A migration locks `todo_items` or `asp_net_users`. | Downtime. | Medium | Additive nullable columns; concurrent indexes; `NOT VALID` FKs; dry-run on 1M rows. |
| R-10 | R1 regression during the workspace retrofit. | Broken login/todos. | Medium | Keep the old access path during rollout; R1 regression suite; canary; revert PR. |
| R-11 | Notification storm after a bulk action. | Queue overload. | Medium | Dedupe per source key; batch limits; email preferences; worker backpressure. |
| R-12 | PII or secrets in audit/logs. | Compliance breach. | Medium | Allow-listed `data`; CT-SECRET; AT-14; code review checklist. |
| R-13 | CSV formula injection. | Client compromise when opened. | Medium | Prefix `= + - @ tab CR` with `'`; CT-REP. |
| R-14 | Session invalidation race allows a revoked session. | Unauthorized access. | Low | Session validator on every request; security stamp; revoke rows in the same transaction; test concurrent request/revoke. |
| R-15 | Scope drift: a deferred `Could` is mistaken for delivered. | False completion. | Medium | Appendix D status `DEF`; API does not expose deferred routes; release gate checks matrix. |
| R-16 | Invitation token leaks through logs or response. | Account/workspace takeover. | Low | Store hash only; raw token only in encrypted payload; never return it; CT-SECRET. |
| R-17 | Reporting reads operational tables and competes with writes. | Latency on writes. | Medium | Read-only queries; indexes; statement timeout; read replica if needed. |
| R-18 | Recurrence template edits create ambiguous occurrence history. | Duplicate or skipped tasks. | Medium | Rule start/occurrence number immutable; update only future schedule; `scheduled_occurrences` ledger. |

## 14.2 Open decisions

| ID | Decision | Default in this document | Needed by | Owner |
| --- | --- | --- | --- | --- |
| OD-01 | Are workspace names unique per owner? | No; duplicate names allowed (TD-V2-09). | R2 | Product |
| OD-02 | What role does the old Owner keep after transfer? | `Admin`. | R2 | Product |
| OD-03 | Account deletion grace period. | 30 days (`Identity:DeletionGraceDays`). | R2 | Product/Legal |
| OD-04 | Can an archived workspace be unarchived? | No route in this release; revisit in R4. | R2 | Product |
| OD-05 | Does a role change require `If-Match`? | No; EF race produces `409`. | R2 | Tech Lead |
| OD-06 | Which PDF library and whether PDF is delivered? | Deferred; flag off. | R4 | Tech Lead/Product |
| OD-07 | Which email provider and idempotency support? | Provider-agnostic `IEmailProvider`; idempotency key passed if supported. | R2 | Platform |
| OD-08 | Passkey library and .NET support. | Deferred; no routes until spike passes. | R4 | Tech Lead |
| OD-09 | SMS provider for phone verification. | Deferred; contract documented but flag off. | R4 | Product |
| OD-10 | Personal data export format. | Deferred; no route in this release. | R4 | Legal/Product |
| OD-11 | Digests and real-time updates. | Deferred; schema/writer compatible. | Post-R4 | Product |
| OD-12 | Which time zone does a workspace report use? | Caller's `time_zone_id`; workspace default later. | R4 | Product |
| OD-13 | Audit retention period. | 365 days. | R4 | Compliance |
| OD-14 | Notification retention period. | 365 days. | R4 | Product |
| OD-15 | Invitation expiry and resend limits. | 7 days; 3 resends/hour; 20 invitations/hour/workspace. | R2 | Product |
| OD-16 | Is bulk update in R2? | Yes; one route; can be removed without schema impact. | R2 | Product |
| OD-17 | Are duplicate todo and saved views in scope? | Deferred (`C`). | Post-R4 | Product |
| OD-18 | Should workspace deletion be immediate hard delete? | No; soft delete + retention purge. | R2 | Product/Legal |
| OD-19 | Audit read by SupportAdministrator: should searches be audited? | Not for reads; metric only. | R4 | Security |
| OD-20 | Exact p95 budgets. | §12.16 proposed values. | R4 | Product/Platform |

## 14.3 Assumptions

| ID | Assumption | If false |
| --- | --- | --- |
| A-01 | Users have one email identity; no multi-email login. | Add an email table and login alias resolution. |
| A-02 | A user may belong to multiple workspaces. | Simplify membership; no schema change likely. |
| A-03 | Global roles are independent of workspace roles. | Revisit BR-WS-005 and the admin matrix. |
| A-04 | Workspace membership is read live; no cross-request cache. | Add invalidation to the cache and tests. |
| A-05 | PostgreSQL supports `xmin`, partial indexes, `SKIP LOCKED`, `jsonb`, GIN. | Choose a different database; TTD assumption fails. |
| A-06 | The SPA sends `X-XSRF-TOKEN` on every state-changing request. | Antiforgery tests fail; fix the client, not the API. |
| A-07 | Invitations are sent by email; the token is delivered in the email link. | Add an in-app invite code route. |
| A-08 | NodaTime TZDB is acceptable for recurrence. | Revisit time-zone source and update tests. |
| A-09 | One worker replica may run, and multiple replicas must be safe. | The claim/lease design still works; load tests cover one and two. |
| A-10 | The email provider supports a retry-safe idempotency key. | Accept a rare duplicate window and document it. |
| A-11 | Reporting can read operational tables within budget at the agreed dataset. | Escalate to materialised view/read replica; no projection table yet. |
| A-12 | The first PlatformAdministrator is bootstrapped outside HTTP. | Add a CLI/seed command; never expose a public bootstrap route. |
| A-13 | Guests are assigned before they can see a todo. | Change `VisibleTo` and the Guest tests. |
| A-14 | Soft-deleted todos are purged after 30 days. | Change retention config and the restore tests. |
| A-15 | The repository remains one API project with vertical slices. | Revisit TTD TD-V2-01/02 and the migration plan. |
| A-16 | Comments are plain text with mentions by user id, not rich HTML. | Sanitize HTML and change the storage/rendering tests. |
| A-17 | No attachments in this increment. | Add object storage and an attachment table/route. |
| A-18 | Locale support is `en` and `vi` initially. | Add locale allow-list configuration and translations. |

## 14.4 Deferred register

| ID | Deferred item | Requirement | Reason | Revisit trigger |
| --- | --- | --- | --- | --- |
| DEF-01 | Passwordless registration | FR-IAM-008 | `Could`; no story. | Product asks for magic-link signup; security review. |
| DEF-02 | Password history | FR-IAM-025 | `Could`; Identity default has no history table. | Compliance requires it. |
| DEF-03 | Passkeys | FR-IAM-018, 060–064; US-IAM-018–020 | Library spike not closed; P2. | OD-08 approved and .NET support verified. |
| DEF-04 | Phone/SMS verification | FR-IAM-032–034; US-IAM-023 | No provider approved. | OD-09 approved. |
| DEF-05 | Personal data export | FR-IAM-076 | `Should`; no story; legal format undecided. | OD-10 approved. |
| DEF-06 | Duplicate todo | FR-TODO-009 | `Could`; low value; copy/create is enough. | Product prioritises it. |
| DEF-07 | Saved views | FR-TODO-048 | `Could`; no schema/story. | Product prioritises it after R4. |
| DEF-08 | Email digests | FR-NOT-010 | `Could`; daily/weekly job not needed for launch. | Notification volume justifies it. |
| DEF-09 | Real-time updates | FR-NOT-011 | `Could`; SignalR adds infrastructure. | UX requires live updates. |
| DEF-10 | PDF export | FR-REP-009; US-REP-005 only covers CSV | `Could`; library decision open. | OD-06 approved. |
| DEF-11 | Reporting projections/materialised views | SRD §7.8 / NFR-PER-003 | TTD v2 direct-query decision. | Measured p95 misses budget after indexes. |
| DEF-12 | Outbox/message broker | SRD §12.1 / US-PLAT-004 | TTD v2 TD-V2-04 conflict; `email_deliveries` is the queue. | Cross-process side effect cannot be atomic. |
| DEF-13 | Per-module DbContext/projects | SRD §8.3 / US-PLAT-002 | TTD v2 TD-V2-01/02. | Module extraction is actually required. |
| DEF-14 | Attachments/object storage | SRD OQ-011 | Out of scope. | Product approves. |
| DEF-15 | Workspace unarchive | OD-04 | Not required for launch. | Product asks for it. |

## 14.5 Release gates

A release cannot ship if any gate fails.

| Gate | R2 | R3 | R4 |
| --- | --- | --- | --- |
| Migrations applied and reversible | M-01…M-06, M-08, M-10 | M-07 | M-09, M-11, M-12 |
| R1 regression suite | Green | Green | Green |
| CT-AUTHZ on all new workspace routes | Green | Green | Green |
| CT-IDOR on every new `{id}` route | Green | Green | Green |
| CT-CSRF on every new state-changing route | Green | Green | Green |
| CT-TX for side effects | Green | Green | Green |
| CT-TIME | n/a | Green | Green |
| Worker lease/duplicate tests | ExpireInvitations | Email, reminders, recurrence | Retention |
| Audit write check | Green | Green | Green |
| Traceability matrix reviewed | Green | Green | Green |
| Rollback rehearsal | Green | Green | Green |
| Security review of deferred list | Green | Green | Green |

# Appendix A — Error Code Registry

## A.1 Error envelope

All errors use `application/problem+json`:

```json
{
  "type": "https://httpstatuses.io/409",
  "title": "Conflict",
  "status": 409,
  "code": "invitation_already_pending",
  "detail": "An invitation is already pending for this email.",
  "correlationId": "0af7651916cd43dd8448eb211c80319c",
  "errors": null
}
```

- `code` is the stable machine contract; `title`/`detail` are human-readable and may be localized.
- `detail` never includes SQL, stack traces, emails, tokens, comment bodies or internal ids beyond the resource id.
- `errors` is present for `validation_failed`, mapping field names to arrays of messages.
- Adding a new code is backward compatible; renaming or removing one is breaking.

## A.2 General and HTTP-level codes

| Code | HTTP | Meaning |
| --- | --- | --- |
| `validation_failed` | 400 | One or more fields failed shape or business validation. |
| `antiforgery_invalid` | 400 | Antiforgery token missing, invalid or for another session. Returned before any handler work. |
| `unauthenticated` | 401 | No valid session cookie or session revoked/expired. |
| `permission_denied` | 403 | Caller can see the resource but lacks the operation permission. |
| `not_found` | 404 | Resource hidden, unknown, or soft-deleted; intentionally indistinguishable. |
| `method_not_allowed` | 405 | Route exists but method is not supported. |
| `concurrency_conflict` | 409 | `If-Match`/`xmin` mismatch or an EF concurrency race could not be resolved idempotently. |
| `precondition_required` | 428 | A resource requiring `If-Match` was called without it. |
| `payload_too_large` | 413 | Request body exceeds the configured limit. |
| `unsupported_media_type` | 415 | Request is not JSON/CSV/form as required. |
| `rate_limited` | 429 | Rate limit exceeded; `Retry-After` is set. |
| `unexpected_error` | 500 | Safe generic error; details only in logs/traces. |
| `feature_disabled` | 503 | A flag-gated route is called while disabled. |
| `not_implemented` | 501 | A documented but deferred capability (for example PDF when flag off). |

## A.3 Identity and account codes

| Code | HTTP | Meaning |
| --- | --- | --- |
| `email_already_registered` | 409 | Registration or email change uses an address already owned by another account. |
| `token_invalid` | 400 | Confirmation/reset/change token is malformed or does not match. |
| `token_expired` | 410 | Token is well-formed but past expiry. |
| `invalid_credentials` | 401 | Email/password pair is wrong (generic; no account-existence hint). |
| `account_locked` | 403 | Lockout is active; `Retry-After` is set. |
| `email_not_confirmed` | 403 | Login or invitation acceptance requires a confirmed email. |
| `invalid_code` | 401 | MFA or recovery code is wrong/used. |
| `mfa_already_enabled` | 409 | Setup called while MFA is already enabled. |
| `mfa_not_enabled` | 400 | Recovery-code generation or MFA-only operation without MFA. |
| `mfa_required_for_role` | 403 | Write requires `amr=mfa` for the caller's global role, or disabling MFA would violate policy. |
| `invalid_current_password` | 400 | Current password confirmation failed. |
| `invalid_password` | 400 | Password policy or confirmation mismatch. |
| `invalid_phone` | 400 | Phone number is not parseable for the configured region. |
| `provider_unknown` | 400 | External provider name is not configured. |
| `provider_unavailable` | 503 | External provider is configured but unreachable. |
| `state_invalid` | 400 | External login `state` is missing, replayed or mismatched. |
| `external_login_failed` | 401 | External assertion could not be validated. |
| `external_already_linked` | 409 | Provider is already linked to this account. |
| `last_login_method` | 409 | Unlinking/removing would leave no usable authentication method. |
| `no_credential` | 404 | Passkey login has no credential for the claimed account (deferred). |
| `invalid_assertion` | 401 | Passkey assertion failed (deferred). |
| `invalid_attestation` | 400 | Passkey registration attestation failed (deferred). |
| `owns_workspaces` | 409 | Account deletion blocked because the user owns active workspaces. |
| `not_pending_deletion` | 409 | Cancellation requested for an account not pending deletion. |
| `invalid_time_zone` | 400 | IANA time zone cannot be resolved. |
| `invalid_locale` | 400 | Locale is not in the allow-list. |

## A.4 Todo codes

| Code | HTTP | Meaning |
| --- | --- | --- |
| `invalid_page_size` | 400 | `pageSize` < 1 or > 100, or `page` < 1. |
| `invalid_sort_field` | 400 | `sort` is not in the allow-list. |
| `workspace_archived` | 409 | Mutation is denied because the workspace is archived. |
| `todo_archived` | 409 | Mutation is denied until the todo is unarchived. |
| `invalid_state_transition` | 409 | Requested status transition is not in §9.6. |
| `use_complete_endpoint` | 400 | `PATCH` tried to set `Completed`; use `POST /complete`. |
| `workspace_immutable` | 400 | Request tried to change `workspaceId` after create. |
| `category_scope_mismatch` | 400 | Category belongs to another scope/workspace. |
| `not_deleted` | 409 | Restore called on a todo that is not deleted. |
| `retention_expired` | 410 | Restore window passed. |
| `too_many_subtasks` | 409 | 100-subtask limit reached. |
| `ids_mismatch` | 400 | Reorder ids are not exactly the parent's subtask ids. |
| `too_many_ids` | 400 | Bulk request exceeds 100 ids. |
| `mixed_scope` | 400 | Bulk ids span personal and workspace scopes. |
| `duplicate_name` | 409 | Category/tag name already exists in the scope (case-insensitive). |
| `category_limit_reached` | 409 | 100 categories per scope. |
| `tag_limit_reached` | 409 | 200 tags per scope. |
| `scope_immutable` | 400 | Update tried to change category/tag scope. |
| `tag_scope_mismatch` | 409 | Tag and todo belong to different scopes. |
| `too_many_tags` | 409 | 20-tag limit per todo. |
| `personal_todo_not_assignable` | 400 | Assignment is only for workspace todos. |

## A.5 Workspace and membership codes

| Code | HTTP | Meaning |
| --- | --- | --- |
| `workspace_limit_reached` | 409 | 20 owned active workspaces. |
| `confirmation_mismatch` | 400 | Workspace delete `confirmName` does not match. |
| `target_not_active_member` | 409 | Ownership transfer target is not an active Admin/Member. |
| `same_owner` | 409 | Transfer target is already the Owner. |
| `final_owner` | 409 | Operation would remove/demote the last active Owner. |
| `owner_must_transfer` | 409 | Owner tried to leave without transferring. |
| `admin_guard` | 409 | Self-modification, last-admin removal or another protected admin operation. |
| `invitation_already_pending` | 409 | A pending invitation exists for this workspace/email. |
| `duplicate_membership` | 409 | Email is already an active member. |
| `invalid_role` | 400 | Role is unknown or not allowed for the caller. |
| `not_pending` | 409 | Invitation is not `Pending` for cancel/resend. |
| `invitation_not_found` | 404 | Token hash is unknown. |
| `invitation_expired` | 410 | Invitation passed `expires_at`. |
| `invitation_unavailable` | 410 | Invitation was cancelled/rejected or otherwise unavailable. |
| `email_mismatch` | 403 | Authenticated email differs from the invitation email. |
| `assignee_not_member` | 409 | Assignee is not an active workspace member. |
| `already_assigned` | 409 | Active assignment already exists. |
| `too_many_assignees` | 409 | 10 active assignees per todo. |
| `invalid_mention` | 400 | Mentioned user is not an eligible active member or cannot view the todo. |
| `invitation_rate_limited` | 429 | Per-workspace invitation/resend limit reached (alias of `rate_limited` if a specific code is preferred). |

## A.6 Scheduling and notification codes

| Code | HTTP | Meaning |
| --- | --- | --- |
| `recurrence_exists` | 409 | A live rule already exists for the template. |
| `recurrence_not_found` | 404 | Todo has no rule. |
| `invalid_recurrence` | 400 | Frequency/interval/weekday/end combination is invalid. |
| `occurrence_conflict` | 409 | A recurrence update would collide with an existing occurrence number. |
| `reminder_in_past` | 400 | Computed reminder time is not in the future. |
| `invalid_reminder` | 400 | Kind/offset/recipient combination is invalid. |
| `reminder_exists` | 409 | Same todo/recipient/kind/time already scheduled. |
| `too_many_reminders` | 409 | 10 active reminders per recipient per todo. |
| `reminder_not_scheduled` | 409 | Update/delete targets a non-`Scheduled` reminder. |
| `unknown_category` | 400 | Notification category is not in the registry. |
| `mandatory_notification` | 400 | Attempt to disable a mandatory category. |
| `notification_not_found` | 404 | Notification id is not the caller's (or unknown). |

## A.7 Reporting and administration codes

| Code | HTTP | Meaning |
| --- | --- | --- |
| `invalid_range` | 400 | `from > to` or malformed date. |
| `range_too_large` | 400 | Trend range exceeds 366 days. |
| `export_too_large` | 413 | Export exceeds 50,000 rows. |
| `invalid_filter` | 400 | Admin search filter is malformed. |
| `reason_required` | 400 | Disable user reason missing or > 500. |
| `privilege_escalation` | 409 | Caller tried to grant a role they do not hold. |
| `idempotency_key_reused` | 409 | Same key used with a different request body. |
| `audit_not_found` | 404 | Audit event id does not exist (if a detail route is added). |
| `email_delivery_not_found` | 404 | Admin email delivery id does not exist. |

## A.8 Codes intentionally not used

| Code | Reason |
| --- | --- |
| `forbidden_hidden` | Hidden resources use `not_found`; do not distinguish. |
| `workspace_not_member` | Same; non-membership is a 404. |
| `csrf_missing` | R1 contract uses `antiforgery_invalid`. |
| `validation.error` | R1 contract uses `validation_failed`. |

# Appendix B — Configuration Keys and Limits

## B.1 Hosting and infrastructure

| Key | Default | Notes |
| --- | --- | --- |
| `Hosting:Role` | `all` | `api`, `worker`, `all`; worker registers background services only. |
| `ConnectionStrings:todo-db` | required | PostgreSQL 17; app role has no DDL rights in production. |
| `ConnectionStrings:todo-db-migrations` | required in production | Migration role; used only by the migration job. |
| `Database:CommandTimeoutSeconds` | 30 | Reporting may override per query. |
| `Database:MaxPoolSize` | 100 | Tune against instance size. |
| `Cors:AllowedOrigins` | required | Exact SPA origins; no wildcard with credentials. |
| `ForwardedHeaders:Enabled` | true behind proxy | Trust only known proxies. |
| `OpenTelemetry:Endpoint` | empty | OTLP endpoint; no PII. |
| `OpenTelemetry:SamplingRatio` | 0.1 | 1.0 in staging for tests. |

## B.2 Authentication, sessions and identity

| Key | Default | Notes |
| --- | --- | --- |
| `Identity:RequireConfirmedEmail` | true | Login and invitation acceptance. |
| `Identity:LockoutFailures` | 5 | Per account. |
| `Identity:LockoutMinutes` | 15 | `Retry-After` value. |
| `Identity:PasswordMinLength` | 12 | 12–128. |
| `Identity:PasswordRequireDigit` | true | Identity option. |
| `Identity:PasswordRequireLower` | true | Identity option. |
| `Identity:PasswordRequireUpper` | true | Identity option. |
| `Identity:PasswordRequireNonAlphanumeric` | true | Identity option. |
| `Identity:SessionAbsoluteDays` | 30 | Hard expiry. |
| `Identity:SessionIdleMinutes` | 120 | Sliding idle check. |
| `Identity:SessionCookieName` | `__Host-todo.auth` | `Secure`, `HttpOnly`, `SameSite=Lax`, no Domain. |
| `Identity:AntiforgeryCookieName` | `__Host-todo.xsrf` | Not `HttpOnly` by design; only the token is readable by the SPA. |
| `Identity:AntiforgeryHeaderName` | `X-XSRF-TOKEN` | Used by all state-changing routes. |
| `Identity:DeletionGraceDays` | 30 | Account purge after request. |
| `Identity:RecoveryCodeCount` | 10 | Generated once on enable/regenerate. |
| `Identity:MfaIssuer` | `Todo` | `otpauth` issuer. |
| `Identity:RememberedBrowserDays` | 30 | If remembered browsers are enabled. |
| `Identity:AllowedLocales` | `en,vi` | Extend deliberately. |

## B.3 Rate limits

| Key | Default | Applies to |
| --- | --- | --- |
| `RateLimits:LoginPerIpPerMinute` | 10 | `/auth/login`, MFA verify, recovery code. |
| `RateLimits:LoginPerEmailPerMinute` | 5 | Same. |
| `RateLimits:RegisterPerIpPerHour` | 5 | `/auth/register`. |
| `RateLimits:ResendPerEmailPerHour` | 3 | `/auth/resend-confirmation`. |
| `RateLimits:ForgotPerEmailPerHour` | 3 | `/auth/forgot-password`. |
| `RateLimits:InvitationsPerWorkspacePerHour` | 20 | Invite/resend. |
| `RateLimits:InvitationResendPerInvitationPerHour` | 3 | Resend. |
| `RateLimits:ExportPerUserPerHour` | 10 | CSV/PDF. |
| `RateLimits:AdminSearchPerUserPerMinute` | 60 | Admin search/read. |

## B.4 Domain limits

| Key | Default | Applies to |
| --- | --- | --- |
| `Limits:OwnedWorkspaces` | 20 | `CreateWorkspace`. |
| `Limits:AssigneesPerTodo` | 10 | `AssignTodo`. |
| `Limits:TagsPerTodo` | 20 | `AssignTag`. |
| `Limits:RemindersPerTodoPerRecipient` | 10 | `CreateReminder`. |
| `Limits:CategoriesPerScope` | 100 | `CreateCategory`. |
| `Limits:TagsPerScope` | 200 | `CreateTag`. |
| `Limits:SubtasksPerTodo` | 100 | `CreateSubtask`. |
| `Limits:MentionsPerComment` | 20 | `AddComment`/`UpdateComment`. |
| `Limits:BulkTodos` | 100 | `BulkUpdateTodos`. |
| `Limits:ExportRows` | 50000 | CSV/PDF. |
| `Limits:MaxTrendDays` | 366 | Trends. |
| `Limits:MaxPageSize` | 100 | All lists. |
| `Limits:DefaultPageSize` | 25 | All lists. |
| `Limits:MaxSearchLength` | 100 | `q`. |
| `Limits:CommentBody` | 5000 | Comments. |
| `Limits:TodoDescription` | 10000 | Todo. |

## B.5 Scheduling and workers

| Key | Default | Notes |
| --- | --- | --- |
| `Workers:EmailPollSeconds` | 5 | `ProcessEmailQueue`. |
| `Workers:EmailBatch` | 20 | Per cycle. |
| `Workers:EmailMaxAttempts` | 7 | Then `Failed`. |
| `Workers:EmailBackoffMinutes` | `1,5,15,60,180,360` | Retry ladder. |
| `Workers:ReminderPollSeconds` | 30 | `ProcessReminders`. |
| `Workers:ReminderBatch` | 100 | Per cycle. |
| `Workers:ReminderMaxAttempts` | 5 | Then `Failed`. |
| `Workers:ReminderGraceMinutes` | 60 | Older than grace → `Skipped`. |
| `Workers:RecurrencePollSeconds` | 60 | `GenerateRecurringTodos`. |
| `Workers:RecurrenceBatch` | 50 | Rules per cycle. |
| `Workers:MaxOccurrencesPerRulePerCycle` | 10 | Backlog cap. |
| `Workers:RecurrenceSkipOlderThanDays` | 30 | Older slots recorded as `Skipped`. |
| `Workers:LeaseMinutes` | 2 | Claim lease for email/reminder/recurrence. |
| `Workers:InvitationExpiryPollMinutes` | 15 | `ExpireInvitations`. |
| `Workers:RetentionRunUtc` | `02:00` | Daily cleanup. |
| `Workers:RetentionBatch` | 1000 | Per table per batch. |
| `Scheduling:RecurrenceTimeZoneResolver` | `Lenient` | NodaTime resolver. |

## B.6 Retention

| Key | Default | Notes |
| --- | --- | --- |
| `Retention:DeletedTodoDays` | 30 | Restore window and purge. |
| `Retention:AccountDeletionGraceDays` | 30 | Alias of identity deletion grace; one source of truth. |
| `Retention:AuditDays` | 365 | Security and workspace audit. |
| `Retention:EmailDeliveryDays` | 90 | Terminal rows only. |
| `Retention:NotificationDays` | 365 | Read notifications. |
| `Retention:SessionDays` | 30 | Expired/revoked sessions. |
| `Retention:IdempotencyHours` | 24 | Keys. |

## B.7 Notification and email

| Key | Default | Notes |
| --- | --- | --- |
| `Email:Provider` | required | `smtp`, `sendgrid`, `ses` or a test provider. |
| `Email:FromAddress` | required | No display name secrets. |
| `Email:FromName` | `Todo` | — |
| `Email:BaseUrl` | required | Used to build links; must be https in production. |
| `Email:TemplateRoot` | embedded | Scriban templates. |
| `Email:DefaultLocale` | `en` | Fallback. |
| `Notifications:PollUnreadSeconds` | 30 | Frontend hint only; not a server setting. |
| `Notifications:InvitationMandatory` | true | Cannot be disabled by users. |
| `Notifications:SecurityMandatory` | true | Cannot be disabled by users. |

## B.8 Reporting and exports

| Key | Default | Notes |
| --- | --- | --- |
| `Reporting:CommandTimeoutSeconds` | 15 | Per dashboard/trend query. |
| `Reporting:MaxRangeDays` | 366 | Trends. |
| `Reporting:CsvMaxRows` | 50000 | Export. |
| `Reporting:PdfEnabled` | false | Deferred. |
| `Reporting:WorkspaceZoneSource` | `Caller` | Future `WorkspaceDefault`. |

## B.9 Feature flags

| Key | Default | Release |
| --- | --- | --- |
| `Features:Workspaces` | false | R2 |
| `Features:Collaboration` | false | R2 |
| `Features:Organization` | false | R2 |
| `Features:AuditWrites` | true | R2 |
| `Features:Notifications` | false | R2 |
| `Features:Scheduling` | false | R3 |
| `Features:Reporting` | false | R4 |
| `Features:Admin` | false | R4 |
| `Features:PdfExport` | false | Deferred |
| `Features:Passkeys` | false | Deferred |
| `Features:PhoneVerification` | false | Deferred |

## B.10 Configuration rules

1. Secrets come from environment variables or a secret store, never from committed JSON.
2. Startup validates required keys and fails fast in production if missing.
3. A boolean flag defaults to `false` for a new feature; an omitted flag is a deployment error, not an accidental enable.
4. Tests override configuration via `ConfigureAppConfiguration`; they do not mutate `appsettings.json`.
5. Changing a limit is a configuration change, not a schema change, unless it encodes a database constraint. Database constraints use the maxima in §5 and are not lowered below the configured operating limit without a migration.

# Appendix C — Release Phasing R2/R3/R4

## C.1 Purpose

The SRD names five releases (R1 Foundation/MVP, R2 Team Collaboration, R3 Productivity Automation, R4 Reporting/Administration, R5 Production Optimization). This document keeps R1 as delivered and uses:

- **R2 — Team Collaboration:** identity remainder, workspaces, members, invitations, collaboration, organization, todo remainder, workspace-aware retrofit, audit writes.
- **R3 — Productivity Automation:** external providers, recurrence, reminders and scheduling workers. Notification core is already in R2 because invitations, assignments and mentions need it.
- **R4 — Reporting and Administration:** dashboards, trends, member summary, CSV, platform administration, audit read, account purge, optional PDF/phone if approved.
- **R5 — Production Optimization:** load tests, backup/restore drill, security hardening, performance tuning. Outside this implementation plan.

Nothing in R3 or R4 is optional unless Appendix D marks it `DEF`. If the team cannot deliver a row marked R3/R4, the product owner must change the matrix before the release, not after.

## C.2 R2 scope

### C.2.1 Schema

M-01 through M-06, M-08 and M-10: Identity extension columns, `security_audit_events`, workspaces/members/invitations/audit, categories/tags/todo_tags, todo workspace/category FKs and subtasks, collaboration tables, notifications/preferences/email deliveries/idempotency keys, plus the `display_name` backfill.

### C.2.2 Slices

| Area | Slices | Requirements |
| --- | --- | --- |
| Identity security | ResendEmailConfirmation, UpdateProfile, UpdatePreferences, ChangeEmail, ConfirmEmailChange, SetupMfa, EnableMfa, GenerateRecoveryCodes, DisableMfa, GetSessions, RevokeSession, RevokeOtherSessions, DeleteAccount, CancelAccountDeletion | FR-IAM-006, 007, 024, 030, 031, 040–047, 054, 070–075, 080–084 |
| Identity external | LinkExternal/UnlinkExternal domain and validation primitives only; provider routes and callbacks are R3 | FR-IAM-052, 053 (primitives; routes R3) |
| Workspaces | Create, GetMy, Get, CheckAccess, Update, Archive, Delete, TransferOwnership | FR-WS-001–006, 008 |
| Members | GetMembers, ChangeRole, Remove, Leave | FR-WS-026–030 |
| Invitations | Invite, Get, Cancel, Resend, GetMy, Preview, Accept, Reject | FR-WS-020–025; FR-IAM-007; US-IAM-004 |
| Collaboration | Assign, RemoveAssignee, GetAssigned, Comments, Activity, Watch | FR-COL-001–010 |
| Notifications | Writer, Inbox, UnreadCount, MarkRead, MarkAllRead, Preferences, Email queue | FR-NOT-001–009 |
| Organization | Categories, Tags, TodoTags | FR-ORG-001–010 |
| Todo remainder | Workspace create/list, archive/unarchive, subtasks, bulk update, filters and search retrofit | FR-TODO-008, 010, 029, 030, 041; FR-TODO-040–047 retrofit |
| Audit writes | Security and workspace events from all retrofitted slices | FR-AUD-001, 003; FR-IAM-083, 095 |
| R1 retrofit | `VisibleTo`, `GetAsync`, workspace scope, session invalidation, audit | §2.5 and Appendix E |

### C.2.3 Workers

- `ExpireInvitations` (15 min).
- `ProcessEmailQueue` (5 s). Invitations, assignments, mentions and security alerts must actually send in R2, so the queue worker ships with the notification core.

### C.2.4 R2 exit criteria

1. Demo journey §1.6 steps 1–4 and 8 pass.
2. All R2 rows in Appendix D are `R2` and covered.
3. CT-AUTHZ, CT-IDOR, CT-CSRF and CT-TX are green.
4. R1 regression suite is green after the retrofit.
5. A workspace with 50k todos deletes within the budget.
6. No cross-tenant response in the synthetic sweep.
7. Rollback rehearsal for the workspace, collaboration and notification flags is complete.
8. `security_audit_events` and `workspace_audit_events` receive rows from every audited R2 slice.
9. In-app notifications and invitation email work end to end; no duplicate notification for the same source key.

## C.3 R3 scope

### C.3.1 Schema

M-07: recurrence rules, scheduled occurrences, reminders. No new notification table is needed; the R2 core is reused.

### C.3.2 Slices

| Area | Slices | Requirements |
| --- | --- | --- |
| External auth | Challenge, Callback, Link, Unlink (Google/Microsoft) | FR-IAM-017, 050–053; US-IAM-015–017 |
| Scheduling | Recurrence CRUD/stop, Reminders CRUD, GenerateRecurringTodos, ProcessReminders | FR-SCH-001–012; US-SCH-001–007 |

### C.3.3 Workers

- `ProcessReminders` (30 s, batch 100).
- `GenerateRecurringTodos` (60 s, batch 50 rules).
- `ProcessEmailQueue` and `ExpireInvitations` continue from R2.

### C.3.4 R3 exit criteria

1. Demo journey §1.6 steps 5–7 pass (scheduling portion).
2. DST golden tests pass in four zones.
3. Two workers over the same batch process each row once.
4. Reminder cancellation after commit prevents sending.
5. Recurrence and reminder emails flow through the R2 email queue without duplicates.
6. SMTP/provider failover and backlog runbook exercised.
7. R2 regression suite remains green.

## C.4 R4 scope

### C.4.1 Schema

M-09, M-11 and M-12: reporting indexes, FK/check validation, `display_name` default removal, retention helper indexes. M-10 backfill is complete in R2. No new reporting tables (X-03).

### C.4.2 Slices

| Area | Slices | Requirements |
| --- | --- | --- |
| Reporting | Personal dashboard, trends, workspace dashboard, member summary, CSV | FR-REP-001–008; US-REP-001–005 |
| Admin users | Search, details, disable, reactivate, assign roles | FR-IAM-090–095; US-ADM-001–004 |
| Audit read | Security audit, workspace audit | FR-AUD-004, 005; US-AUD-002 |
| Email status read | Admin delivery list | FR-NOT-009; US-NOT-006 |
| Account purge | Retention cleanup for pending deletion | FR-IAM-075; NFR-REL-007 |
| Optional | PDF export, phone verification, passkeys | DEF unless OD-06/OD-09/OD-08 close |

### C.4.3 Workers

- `RunRetentionCleanup` daily.
- Admin/reactivation has no worker; it is synchronous.
- Reporting has no worker and no projection.

### C.4.4 R4 exit criteria

1. Demo journey §1.6 steps 7–9 pass.
2. Dashboard totals match seeded SQL spot checks.
3. p95 budgets in §12.16 are met or an approved escalation is documented.
4. Only PlatformAdministrator with MFA can write admin state; Standard/Support cannot.
5. Last administrator and self-modification guards are tested.
6. Every admin action produces an audit row with before/after.
7. CSV injection tests pass; export limit enforced.
8. Retention job deletes only past-cutoff rows.
9. R2/R3 regression suites remain green.

## C.5 R5 scope (outside this plan)

| Item | Why it is not R2–R4 |
| --- | --- |
| Load tests at production scale | Needs a production-like environment and agreed workload. |
| Backup/restore drill | Operational, not an API feature. |
| Penetration test and threat-model review | Scheduled after the full surface exists. |
| Query/index tuning from production telemetry | Requires real data. |
| Read replica / materialised views | Only if metrics trigger the escalation. |

## C.6 Requirement-to-release summary

| Release | FR groups in scope | US groups in scope |
| --- | --- | --- |
| R2 | IAM remainder, TODO remainder, WS, COL, ORG, NOT core, AUD writes | IAM-003/004/011–014/021–022/024–028, TODO-008/009/013–015, WS, MEM, COL, ORG, NOT-001–009, AUD-001 |
| R3 | IAM external, SCH | IAM-015–017, SCH |
| R4 | REP, ADM, AUD read, IAM admin | REP, ADM (IAM-090–095), AUD-002/004/005/006, US-NOT-006 |
| DEF | IAM passkeys/phone/passwordless/password history/export, TODO duplicate/saved views, NOT digest/real-time, REP PDF | IAM-018–020/023, etc. |

The authoritative row-by-row mapping is Appendix D.

# Appendix D — Complete FR/US Traceability Matrix

This appendix is the single source of truth for scope. It lists every functional requirement, every non-functional requirement and every user story in the SRD/USAC. A requirement is not “done” because a route exists; its status here is the release contract.

## D.1 Status legend

| Status | Meaning |
| --- | --- |
| R1 | Delivered in the Identity + personal-todo baseline; regression only. |
| R2 | Delivered in R2 (team collaboration and foundations). |
| R3 | Delivered in R3 (external providers and scheduling). |
| R4 | Delivered in R4 (reporting, administration, audit read). |
| DEF | Explicitly deferred; see §14.4. |
| N/A | Not an API deliverable or superseded by an approved TTD v2 decision. |

## D.2 Functional requirements (FR-*)

| ID | Requirement | Priority | Status | Coverage / note |
| --- | --- | --- | --- | --- |
| FR-IAM-001 | System shall allow visitors to register using email and password | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-IAM-002 | System shall validate email uniqueness | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-IAM-003 | System shall validate password policy | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-IAM-004 | System shall send email confirmation links | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-IAM-005 | System shall validate email confirmation tokens | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-IAM-006 | System shall allow users to resend confirmation | M | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-007 | System shall allow users to register through an invitation | S | **R2** | `POST /auth/register` optional `invitationToken` + `POST /invitations/accept` (§10.1.1, §10.4.2). |
| FR-IAM-008 | System may support passwordless registration | C | **DEF** | Passwordless registration is `Could`; no route until product asks (DEF-01). |
| FR-IAM-010 | System shall authenticate users using email and password | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-IAM-011 | System shall issue secure authentication cookies | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-IAM-012 | System shall allow users to logout | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-IAM-013 | System shall support persistent and non-persistent login | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-IAM-014 | System shall prevent unauthorized access | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-IAM-015 | System shall support account lockout | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-IAM-016 | System shall track failed authentication attempts | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-IAM-017 | System shall support external authentication providers | S | **R3** | §6.1 external routes; provider configuration (§7.2, §10.1). |
| FR-IAM-018 | System shall support passkey authentication | S | **DEF** | Passkey contract reserved; no routes until OD-08 closes (DEF-03). |
| FR-IAM-019 | System shall provide current authentication status | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-IAM-020 | System shall allow users to change passwords | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-IAM-021 | System shall provide password recovery | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-IAM-022 | System shall validate password reset tokens | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-IAM-023 | System shall enforce password requirements | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-IAM-024 | System shall support session invalidation after security-sensitive changes | M | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-025 | System should support configurable password history | C | **DEF** | Password history not required by Identity default (DEF-02). |
| FR-IAM-030 | System shall allow users to change email addresses | M | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-031 | System shall require confirmation of a new email address | M | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-032 | System shall allow users to add phone numbers | S | **DEF** | Contract in §6.1/§7.2; no SMS provider (DEF-04, OD-09). |
| FR-IAM-033 | System shall verify phone numbers | S | **DEF** | Contract in §6.1/§7.2; no SMS provider (DEF-04, OD-09). |
| FR-IAM-034 | System shall allow users to change or remove phone numbers | S | **DEF** | Contract in §6.1/§7.2; no SMS provider (DEF-04, OD-09). |
| FR-IAM-040 | System shall support MFA enrollment | M | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-041 | System shall support authenticator applications | M | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-042 | System shall allow users to verify MFA configuration | M | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-043 | System shall generate recovery codes | M | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-044 | System shall validate recovery codes | M | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-045 | System shall allow users to disable MFA securely | M | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-046 | System should support remembered browsers | S | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-047 | System should support MFA enforcement for platform administrators | M | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-050 | System should support Google authentication | S | **R3** | §6.1 external routes; provider configuration (§7.2, §10.1). |
| FR-IAM-051 | System should support Microsoft authentication | S | **R3** | §6.1 external routes; provider configuration (§7.2, §10.1). |
| FR-IAM-052 | System should allow external account linking | S | **R3** | §6.1 external routes; provider configuration (§7.2, §10.1). |
| FR-IAM-053 | System should allow external account unlinking | S | **R3** | §6.1 external routes; provider configuration (§7.2, §10.1). |
| FR-IAM-054 | System shall prevent removal of the last usable authentication method | M | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-060 | System should allow passkey registration | S | **DEF** | Passkey contract reserved; no routes until OD-08 closes (DEF-03). |
| FR-IAM-061 | System should allow passkey authentication | S | **DEF** | Passkey contract reserved; no routes until OD-08 closes (DEF-03). |
| FR-IAM-062 | System should list registered passkeys | S | **DEF** | Passkey contract reserved; no routes until OD-08 closes (DEF-03). |
| FR-IAM-063 | System should allow passkey removal | S | **DEF** | Passkey contract reserved; no routes until OD-08 closes (DEF-03). |
| FR-IAM-064 | System should support passkey recovery scenarios | S | **DEF** | Passkey contract reserved; no routes until OD-08 closes (DEF-03). |
| FR-IAM-070 | System shall display the current user's profile | M | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-071 | System shall allow profile updates | M | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-072 | System shall allow avatar updates | S | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-073 | System shall store language preferences | S | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-074 | System shall store time-zone preferences | M | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-075 | System shall support account deactivation or deletion | M | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-076 | System should support personal data export | S | **DEF** | Personal data export not in USAC; format open (DEF-05, OD-10). |
| FR-IAM-080 | System should allow users to view active sessions | S | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-081 | System should allow revocation of individual sessions | S | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-082 | System should allow revocation of other sessions | S | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-083 | System shall track relevant authentication events | M | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-084 | System shall support global session invalidation after account compromise | M | **R2** | §6.1 route + §10.1; §7.2 schema. |
| FR-IAM-090 | Platform administrators shall search users | M | **R4** | §6.2 admin routes; §10.1.3, §10.10. |
| FR-IAM-091 | Platform administrators shall view user details | M | **R4** | §6.2 admin routes; §10.1.3, §10.10. |
| FR-IAM-092 | Platform administrators shall disable accounts | M | **R4** | §6.2 admin routes; §10.1.3, §10.10. |
| FR-IAM-093 | Platform administrators shall reactivate accounts | M | **R4** | §6.2 admin routes; §10.1.3, §10.10. |
| FR-IAM-094 | Platform administrators shall assign global roles | M | **R4** | §6.2 admin routes; §10.1.3, §10.10. |
| FR-IAM-095 | System shall record administrative security actions | M | **R4** | §6.2 admin routes; §10.1.3, §10.10. |
| FR-TODO-001 | User shall create a personal todo | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-002 | User shall retrieve a todo | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-003 | User shall update a todo | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-004 | User shall complete a todo | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-005 | User shall reopen a todo | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-006 | User shall delete a todo | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-007 | User should restore deleted todos | S | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-008 | User should archive todos | S | **R2** | §6.3 + §10.2; §7.3 schema. |
| FR-TODO-009 | User should duplicate todos | C | **DEF** | Deferred `Could`; not exposed (DEF-06). |
| FR-TODO-010 | User should bulk update todos | S | **R2** | §6.3 + §10.2; §7.3 schema. |
| FR-TODO-020 | Todo shall have a title | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-021 | Todo may have a description | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-022 | Todo shall have a status | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-023 | Todo may have a priority | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-024 | Todo may have a due date | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-025 | Todo shall record creation time | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-026 | Todo shall record modification time | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-027 | Todo shall record completion time | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-028 | Todo shall have an owner | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-029 | Todo may belong to a workspace | M | **R2** | §6.3 + §10.2; §7.3 schema. |
| FR-TODO-030 | Todo may have subtasks | M | **R2** | §6.3 + §10.2; §7.3 schema. |
| FR-TODO-040 | System shall list current user's personal todos | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-041 | System shall list workspace todos accessible to the user | M | **R2** | §6.3 + §10.2; §7.3 schema. |
| FR-TODO-042 | System shall filter by status | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-043 | System shall filter by priority | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-044 | System shall filter by due date | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-045 | System shall search by title and description | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-046 | System shall support sorting | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-047 | System shall support pagination | M | **R1** | R1 baseline; regression test mandatory (§12, Appendix E). |
| FR-TODO-048 | System should support saved views | C | **DEF** | Deferred `Could`; no route (DEF-07). |
| FR-WS-001 | User shall create a workspace | M | **R2** | §6.4 + §10.3–10.4; §7.4 schema. |
| FR-WS-002 | Owner shall update workspace information | M | **R2** | §6.4 + §10.3–10.4; §7.4 schema. |
| FR-WS-003 | User shall list accessible workspaces | M | **R2** | §6.4 + §10.3–10.4; §7.4 schema. |
| FR-WS-004 | Owner shall archive a workspace | S | **R2** | §6.4 + §10.3–10.4; §7.4 schema. |
| FR-WS-005 | Owner shall delete a workspace | M | **R2** | §6.4 + §10.3–10.4; §7.4 schema. |
| FR-WS-006 | Owner shall transfer ownership | S | **R2** | §6.4 + §10.3–10.4; §7.4 schema. |
| FR-WS-007 | User shall switch active workspaces | M | **N/A** | Frontend workspace selection; API returns accessible workspaces and accepts `workspaceId`. |
| FR-WS-008 | Workspace shall have a default owner | M | **R2** | §6.4 + §10.3–10.4; §7.4 schema. |
| FR-WS-020 | Authorized user shall invite members | M | **R2** | §6.4 + §10.3–10.4; §7.4 schema. |
| FR-WS-021 | System shall send invitation emails | M | **R2** | §6.4 + §10.3–10.4; §7.4 schema. |
| FR-WS-022 | Invitee shall accept invitations | M | **R2** | §6.4 + §10.3–10.4; §7.4 schema. |
| FR-WS-023 | Invitee shall reject invitations | S | **R2** | §6.4 + §10.3–10.4; §7.4 schema. |
| FR-WS-024 | Authorized user shall cancel invitations | M | **R2** | §6.4 + §10.3–10.4; §7.4 schema. |
| FR-WS-025 | System shall expire invitations | M | **R2** | §6.4 + §10.3–10.4; §7.4 schema. |
| FR-WS-026 | Owner shall change member roles | M | **R2** | §6.4 + §10.3–10.4; §7.4 schema. |
| FR-WS-027 | Owner shall remove members | M | **R2** | §6.4 + §10.3–10.4; §7.4 schema. |
| FR-WS-028 | Member shall leave a workspace | M | **R2** | §6.4 + §10.3–10.4; §7.4 schema. |
| FR-WS-029 | System shall prevent duplicate active memberships | M | **R2** | §6.4 + §10.3–10.4; §7.4 schema. |
| FR-WS-030 | System shall enforce workspace-specific permissions | M | **R2** | §6.4 + §10.3–10.4; §7.4 schema. |
| FR-COL-001 | User shall assign tasks to workspace members | M | **R2** | §6.5 + §10.5; §7.5 schema. |
| FR-COL-002 | User shall remove task assignments | M | **R2** | §6.5 + §10.5; §7.5 schema. |
| FR-COL-003 | User shall view assigned tasks | M | **R2** | §6.5 + §10.5; §7.5 schema. |
| FR-COL-004 | User shall add comments | M | **R2** | §6.5 + §10.5; §7.5 schema. |
| FR-COL-005 | User shall edit permitted comments | M | **R2** | §6.5 + §10.5; §7.5 schema. |
| FR-COL-006 | User shall delete permitted comments | M | **R2** | §6.5 + §10.5; §7.5 schema. |
| FR-COL-007 | User should mention other members | S | **R2** | §6.5 + §10.5; §7.5 schema. |
| FR-COL-008 | User should follow or watch tasks | S | **R2** | §6.5 + §10.5; §7.5 schema. |
| FR-COL-009 | System should maintain task activity history | S | **R2** | §6.5 + §10.5; §7.5 schema. |
| FR-COL-010 | System shall notify assigned users | M | **R2** | §6.5 + §10.5; §7.5 schema. |
| FR-ORG-001 | User shall create categories | M | **R2** | §6.6 + §10.6; §7.6 schema. |
| FR-ORG-002 | User shall update categories | M | **R2** | §6.6 + §10.6; §7.6 schema. |
| FR-ORG-003 | User shall delete categories | M | **R2** | §6.6 + §10.6; §7.6 schema. |
| FR-ORG-004 | User shall create tags | M | **R2** | §6.6 + §10.6; §7.6 schema. |
| FR-ORG-005 | User shall update tags | M | **R2** | §6.6 + §10.6; §7.6 schema. |
| FR-ORG-006 | User shall delete tags | M | **R2** | §6.6 + §10.6; §7.6 schema. |
| FR-ORG-007 | User shall associate tags with todos | M | **R2** | §6.6 + §10.6; §7.6 schema. |
| FR-ORG-008 | User shall filter todos by category | M | **R2** | §6.6 + §10.6; §7.6 schema. |
| FR-ORG-009 | User shall filter todos by tag | M | **R2** | §6.6 + §10.6; §7.6 schema. |
| FR-ORG-010 | User shall manage subtask ordering | S | **R2** | §6.6 + §10.6; §7.6 schema. |
| FR-SCH-001 | User shall configure recurring tasks | M | **R3** | §6.7 + §10.7; §11.4–11.5; §9.4. |
| FR-SCH-002 | System shall support daily recurrence | M | **R3** | §6.7 + §10.7; §11.4–11.5; §9.4. |
| FR-SCH-003 | System shall support weekly recurrence | M | **R3** | §6.7 + §10.7; §11.4–11.5; §9.4. |
| FR-SCH-004 | System shall support monthly recurrence | M | **R3** | §6.7 + §10.7; §11.4–11.5; §9.4. |
| FR-SCH-005 | System should support yearly recurrence | S | **R3** | §6.7 + §10.7; §11.4–11.5; §9.4. |
| FR-SCH-006 | User shall configure custom recurrence | S | **R3** | §6.7 + §10.7; §11.4–11.5; §9.4. |
| FR-SCH-007 | User shall create reminders | M | **R3** | §6.7 + §10.7; §11.4–11.5; §9.4. |
| FR-SCH-008 | User shall update reminders | M | **R3** | §6.7 + §10.7; §11.4–11.5; §9.4. |
| FR-SCH-009 | User shall delete reminders | M | **R3** | §6.7 + §10.7; §11.4–11.5; §9.4. |
| FR-SCH-010 | System shall calculate occurrences using configured time zones | M | **R3** | §6.7 + §10.7; §11.4–11.5; §9.4. |
| FR-SCH-011 | System shall prevent duplicate task occurrences | M | **R3** | §6.7 + §10.7; §11.4–11.5; §9.4. |
| FR-SCH-012 | System shall handle daylight-saving changes | M | **R3** | §6.7 + §10.7; §11.4–11.5; §9.4. |
| FR-NOT-001 | System shall create in-app notifications | M | **R2** | §6.8 + §10.8; §11.3; §7.8 schema. |
| FR-NOT-002 | System shall send email notifications | M | **R2** | §6.8 + §10.8; §11.3; §7.8 schema. |
| FR-NOT-003 | User shall list notifications | M | **R2** | §6.8 + §10.8; §11.3; §7.8 schema. |
| FR-NOT-004 | User shall view unread count | M | **R2** | §6.8 + §10.8; §11.3; §7.8 schema. |
| FR-NOT-005 | User shall mark notifications as read | M | **R2** | §6.8 + §10.8; §11.3; §7.8 schema. |
| FR-NOT-006 | User shall mark all notifications as read | S | **R2** | §6.8 + §10.8; §11.3; §7.8 schema. |
| FR-NOT-007 | User shall manage notification preferences | M | **R2** | §6.8 + §10.8; §11.3; §7.8 schema. |
| FR-NOT-008 | System shall retry failed email delivery | M | **R2** | §6.8 + §10.8; §11.3; §7.8 schema. |
| FR-NOT-009 | System shall record delivery status | M | **R2** | §6.8 + §10.8; §11.3; §7.8 schema. |
| FR-NOT-010 | System should support daily and weekly digests | C | **DEF** | Deferred `Could` (DEF-08/DEF-09); schema/writer compatible. |
| FR-NOT-011 | System should support real-time updates | C | **DEF** | Deferred `Could` (DEF-08/DEF-09); schema/writer compatible. |
| FR-REP-001 | User shall view personal dashboard | M | **R4** | §6.9 + §10.9; §7.8; §12.13/§12.16. |
| FR-REP-002 | User shall view total task count | M | **R4** | §6.9 + §10.9; §7.8; §12.13/§12.16. |
| FR-REP-003 | User shall view completed task count | M | **R4** | §6.9 + §10.9; §7.8; §12.13/§12.16. |
| FR-REP-004 | User shall view overdue task count | M | **R4** | §6.9 + §10.9; §7.8; §12.13/§12.16. |
| FR-REP-005 | User shall view productivity trends | S | **R4** | §6.9 + §10.9; §7.8; §12.13/§12.16. |
| FR-REP-006 | Workspace owner shall view workspace statistics | M | **R4** | §6.9 + §10.9; §7.8; §12.13/§12.16. |
| FR-REP-007 | Authorized users shall view member task summaries | S | **R4** | §6.9 + §10.9; §7.8; §12.13/§12.16. |
| FR-REP-008 | User should export reports to CSV | S | **R4** | §6.9 + §10.9; §7.8; §12.13/§12.16. |
| FR-REP-009 | User may export reports to PDF | C | **DEF** | PDF deferred `Could` (DEF-10, OD-06). |
| FR-AUD-001 | System shall record security-related events | M | **R2** | §6.2/§10.10; audit tables §5.2.3/§5.3; retention §11.7. |
| FR-AUD-002 | System shall record administrative actions | M | **R4** | §6.2/§10.10; audit tables §5.2.3/§5.3; retention §11.7. |
| FR-AUD-003 | System shall record workspace membership changes | M | **R2** | §6.2/§10.10; audit tables §5.2.3/§5.3; retention §11.7. |
| FR-AUD-004 | System shall support audit history queries | S | **R4** | §6.2/§10.10; audit tables §5.2.3/§5.3; retention §11.7. |
| FR-AUD-005 | System shall enforce access to audit information | M | **R4** | §6.2/§10.10; audit tables §5.2.3/§5.3; retention §11.7. |
| FR-AUD-006 | System shall apply approved audit retention policies | M | **R4** | §6.2/§10.10; audit tables §5.2.3/§5.3; retention §11.7. |

**FR count:** 172. Every ID above appears once.

## D.3 Non-functional requirements (NFR-*)

| ID | Requirement | Status | Coverage / note |
| --- | --- | --- | --- |
| NFR-SEC-001 | All production communication shall use HTTPS | **R1** | Covered by §2, §8–13 and the release gates. |
| NFR-SEC-002 | Passwords shall be hashed using supported Identity mechanisms | **R1** | Covered by §2, §8–13 and the release gates. |
| NFR-SEC-003 | Sensitive authentication operations shall be rate-limited | **R2** | Rate limits in §2.7/B.3; CT-CSRF/rate tests. |
| NFR-SEC-004 | Protected resources shall use resource-level authorization | **R2** | Workspace/todo/admin authorization matrix §8. |
| NFR-SEC-005 | Authentication credentials shall never be logged | **R1** | Covered by §2, §8–13 and the release gates. |
| NFR-SEC-006 | Cookie-authenticated state-changing operations shall have CSRF protection | **R1** | Covered by §2, §8–13 and the release gates. |
| NFR-SEC-007 | Secrets shall be stored outside source control | **R1** | Covered by §2, §8–13 and the release gates. |
| NFR-SEC-008 | Administrative and sensitive security operations shall be auditable | **R2** | Audit writes §10.10; read R4. |
| NFR-PER-001 | Collection endpoints shall support pagination | **R1** | R1 lists; all new lists use the same paging contract. |
| NFR-PER-002 | Database queries shall use appropriate indexes | **R2** | Indexes §5.10; CT-PERF. |
| NFR-PER-003 | Dashboard calculations shall avoid loading unnecessary records | **R4** | Aggregate SQL, no projection; escalation §10.9. |
| NFR-PER-004 | Long-running operations shall be processed asynchronously | **R2** | Email queue/workers R2; scheduling workers R3. |
| NFR-PER-005 | The system shall be load-tested against agreed workloads | **N/A** | Load test at production scale is R5/operational (C.5). |
| NFR-REL-001 | Application errors shall be centrally monitored | **R2** | Structured logs/metrics §13.6. |
| NFR-REL-002 | Background jobs shall support retries | **R2** | Retry/backoff §11.3; workers. |
| NFR-REL-003 | Business operations shall not be duplicated due to retry | **R2** | Idempotency/unique keys §9. |
| NFR-REL-004 | Database backups shall be automated | **N/A** | Automated backups are operational (R5). |
| NFR-REL-005 | Restore procedures shall be tested | **N/A** | Restore drill is operational (R5). |
| NFR-REL-006 | Health checks shall be available | **R1** | `/health/live` and `/health/ready` §6.10. |
| NFR-REL-007 | Deployment shall support safe schema evolution | **R2** | Expand/contract migrations §13. |
| NFR-SCA-001 | API instances should be horizontally scalable. | **R1** | Covered by §2, §8–13 and the release gates. |
| NFR-SCA-002 | Worker instances should support concurrent processing safely. | **R2** | `SKIP LOCKED` leases §11.2. |
| NFR-SCA-003 | Module boundaries should allow future extraction if necessary. | **R2** | Single project adaptation §2.4 X-02. |
| NFR-SCA-004 | Database queries should support increasing task volumes. | **R4** | Reporting indexes/escalation §10.9. |
| NFR-MAI-001 | Code must follow vertical slice organization. | **R1** | Covered by §2, §8–13 and the release gates. |
| NFR-MAI-002 | Modules must enforce ownership boundaries. | **R2** | AT-01/02/07/13. |
| NFR-MAI-003 | Public module contracts must be explicit. | **R2** | Shared kernel §4.3. |
| NFR-MAI-004 | Feature behavior must be testable independently. | **R1** | Covered by §2, §8–13 and the release gates. |
| NFR-MAI-005 | API contracts must be documented. | **R1** | Covered by §2, §8–13 and the release gates. |
| NFR-MAI-006 | Database changes must be version-controlled. | **R1** | Covered by §2, §8–13 and the release gates. |
| NFR-UX-001 | Interface shall be responsive. | **N/A** | Frontend implementation; API not applicable. |
| NFR-UX-002 | Forms shall provide validation feedback. | **N/A** | Frontend forms; API returns `validation_failed` errors with field keys. |
| NFR-UX-003 | Operations shall show loading and error states. | **N/A** | Frontend loading/error states; API returns problem details. |
| NFR-UX-004 | Empty states shall provide useful guidance. | **N/A** | Frontend empty states; API returns empty page/zero totals. |
| NFR-UX-005 | Core workflows shall support keyboard navigation. | **N/A** | Frontend keyboard navigation. |
| NFR-UX-006 | Accessibility requirements shall be validated. | **N/A** | Frontend accessibility validation. |

**NFR count:** 36.

## D.4 User stories (US-*)

| ID | Story | Status | Coverage / note |
| --- | --- | --- | --- |
| US-IAM-001 | Register with Email and Password | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-002 | Confirm Email Address | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-003 | Resend Email Confirmation | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-004 | Register Through Workspace Invitation | **R2** | `POST /auth/register` with invitation token + accept; §10.1.1/§10.4.2. |
| US-IAM-005 | Login | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-006 | Logout | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-007 | View Current User | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-008 | Request Password Reset | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-009 | Reset Password | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-010 | Change Password | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-011 | Enable Authenticator MFA | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-012 | Login with MFA | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-013 | Generate Recovery Codes | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-014 | Disable MFA | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-015 | Login with Google or Microsoft | **R3** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-016 | Link External Account | **R3** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-017 | Unlink External Account | **R3** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-018 | Register Passkey | **DEF** | Passkeys deferred (DEF-03, OD-08). |
| US-IAM-019 | Login with Passkey | **DEF** | Passkeys deferred (DEF-03, OD-08). |
| US-IAM-020 | Manage Passkeys | **DEF** | Passkeys deferred (DEF-03, OD-08). |
| US-IAM-021 | View and Update Profile | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-022 | Update Email | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-023 | Manage Phone Number | **DEF** | Phone contract only; deferred (DEF-04). |
| US-IAM-024 | Manage Account Preferences | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-025 | Delete Account | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-026 | View Active Sessions | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-027 | Revoke a Session | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-IAM-028 | Revoke All Other Sessions | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-TODO-001 | Create Personal Todo | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-TODO-002 | View Personal Todos | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-TODO-003 | View Todo Details | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-TODO-004 | Update Todo | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-TODO-005 | Complete Todo | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-TODO-006 | Reopen Todo | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-TODO-007 | Delete Todo | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-TODO-008 | Restore Todo | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-TODO-009 | Archive Todo | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-TODO-010 | Search Todos | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-TODO-011 | Filter Todos | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-TODO-012 | Sort and Paginate Todos | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-TODO-013 | Create Subtask | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-TODO-014 | Update and Complete Subtask | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-TODO-015 | Reorder Subtasks | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-WS-001 | Create Workspace | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-WS-002 | View My Workspaces | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-WS-003 | Update Workspace | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-WS-004 | Archive Workspace | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-WS-005 | Delete Workspace | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-WS-006 | Transfer Workspace Ownership | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-MEM-001 | Invite Workspace Member | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-MEM-002 | Accept Invitation | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-MEM-003 | Reject Invitation | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-MEM-004 | Cancel Invitation | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-MEM-005 | Resend Invitation | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-MEM-006 | View Members | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-MEM-007 | Change Member Role | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-MEM-008 | Remove Member | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-MEM-009 | Leave Workspace | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-MEM-010 | Check Workspace Permissions | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-COL-001 | Assign Task | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-COL-002 | Remove Assignment | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-COL-003 | View My Assigned Tasks | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-COL-004 | Add Comment | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-COL-005 | Edit Comment | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-COL-006 | Delete Comment | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-COL-007 | View Task Activity | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-COL-008 | Mention a Workspace Member | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-COL-009 | Watch a Task | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-ORG-001 | Create Category | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-ORG-002 | Update Category | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-ORG-003 | Delete Category | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-ORG-004 | Create Tag | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-ORG-005 | Assign and Remove Tags | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-ORG-006 | Filter by Category and Tag | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-SCH-001 | Configure Recurring Todo | **R3** | Covered by the release row in Appendix C and the route/test matrix. |
| US-SCH-002 | Generate Recurring Occurrence | **R3** | Covered by the release row in Appendix C and the route/test matrix. |
| US-SCH-003 | Update Recurrence Rule | **R3** | Covered by the release row in Appendix C and the route/test matrix. |
| US-SCH-004 | Stop Recurrence | **R3** | Covered by the release row in Appendix C and the route/test matrix. |
| US-SCH-005 | Create Reminder | **R3** | Covered by the release row in Appendix C and the route/test matrix. |
| US-SCH-006 | Update Reminder | **R3** | Covered by the release row in Appendix C and the route/test matrix. |
| US-SCH-007 | Delete Reminder | **R3** | Covered by the release row in Appendix C and the route/test matrix. |
| US-NOT-001 | Receive In-App Notification | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-NOT-002 | View Notifications | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-NOT-003 | Mark Notification as Read | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-NOT-004 | Manage Notification Preferences | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-NOT-005 | Send Email Notification | **R2** | Covered by the release row in Appendix C and the route/test matrix. |
| US-NOT-006 | View Email Delivery Status | **R4** | Admin delivery read §6.2/§10.10.3. |
| US-REP-001 | View Personal Dashboard | **R4** | Covered by the release row in Appendix C and the route/test matrix. |
| US-REP-002 | View Productivity Trends | **R4** | Covered by the release row in Appendix C and the route/test matrix. |
| US-REP-003 | View Workspace Dashboard | **R4** | Covered by the release row in Appendix C and the route/test matrix. |
| US-REP-004 | View Member Task Summary | **R4** | Covered by the release row in Appendix C and the route/test matrix. |
| US-REP-005 | Export Tasks to CSV | **R4** | Covered by the release row in Appendix C and the route/test matrix. |
| US-ADM-001 | Search Users | **R4** | Covered by the release row in Appendix C and the route/test matrix. |
| US-ADM-002 | Disable User Account | **R4** | Covered by the release row in Appendix C and the route/test matrix. |
| US-ADM-003 | Reactivate User Account | **R4** | Covered by the release row in Appendix C and the route/test matrix. |
| US-ADM-004 | Manage Global Roles | **R4** | Covered by the release row in Appendix C and the route/test matrix. |
| US-AUD-001 | Record Security Events | **R2** | Audit writes in R2; read API R4. |
| US-AUD-002 | View Audit History | **R4** | Covered by the release row in Appendix C and the route/test matrix. |
| US-PLAT-001 | Bootstrap Modular Monolith | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-PLAT-002 | Configure Module Persistence | **N/A** | Superseded by TTD v2 one-DbContext decision (X-02); module ownership by folders/tests. |
| US-PLAT-003 | Standardize API Errors | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-PLAT-004 | Implement Outbox Processing | **N/A** | Superseded; no outbox (X-01, DEF-12). |
| US-PLAT-005 | Implement Health Monitoring | **R1** | Health checks §6.10; worker health §11.8. |
| US-NFR-001 | Secure API Access | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-NFR-002 | Protect Browser Authentication | **R1** | Covered by the release row in Appendix C and the route/test matrix. |
| US-NFR-003 | Maintain Application Performance | **R4** | Covered by the release row in Appendix C and the route/test matrix. |
| US-NFR-004 | Reliable Database Recovery | **N/A** | Backup/restore is operational R5 (C.5). |
| US-NFR-005 | Accessibility and Responsive Design | **N/A** | Frontend accessibility; not an API deliverable. |

**US count:** 108. No story is omitted.

## D.5 Coverage checks

| Check | Result |
| --- | --- |
| FR IDs in SRD | 172 |
| FR IDs in this matrix | 172 |
| NFR IDs in SRD | 36 |
| NFR IDs in this matrix | 36 |
| US stories in USAC | 108 |
| US stories in this matrix | 108 |
| Requirements with no route but a status | All `DEF`/`N/A` rows have a reason in §14.4 or the note. |
| Requirements with a route but no status | None; every route maps to a row above. |


# Appendix E — R1 Retrofit Checklist

## E.1 Why this exists

R1 implemented Identity and personal todos with a personal-owner-only access path. R2 adds workspaces, role-based todo access, audit and session invalidation. The new modules are not correct if the old slices still bypass the new rules. This checklist is a release gate: **no R2 flag may be enabled for all users until every applicable row is checked.**

## E.2 Shared infrastructure retrofit

| Item | Change | Test | Release |
| --- | --- | --- | --- |
| `ITodoAccess` | Add `Evaluate`, `GetAsync` and `VisibleTo`; keep `GetAccess` only as `[Obsolete]` during rollout. | Unit table tests for every role/assignment combination; AT-13. | R2 |
| `TodoAccess` implementation | Load membership + active assignment; return `Hidden` for non-member/Guest-unassigned; `Denied` only when visible. | CT-AUTHZ, CT-IDOR. | R2 |
| `ICurrentUser` | Add `SessionId`, `Email`, `GlobalRoles`, `HasMfa`, `TimeZoneId`, `Locale`; keep `UserId` nullable. | Unit/claims tests; DI validation. | R2 |
| `IWorkspaceAccess` / `RolePermissions` | Add permission table and membership lookup. | T-WS-018, T-WS-016. | R2 |
| `IAuditWriter` | Add security/workspace audit writes. | T-AUD-001, T-AUD-005. | R2 |
| `IEmailQueue` | Add durable email rows with protected payload. | T-WS-009, T-NOT-006. | R2 |
| `INotificationWriter` | Add in-app/email notifications with dedupe. | T-NOT-001/002. | R2 |
| `IReminderScheduler` | Add hooks, initially no-op if scheduling is off. | T-SCH-011. | R2/R3 |
| `AntiforgeryFilter` | Add optional shared filter; R1 manual validation remains valid. | CT-CSRF. | R2 |
| `InTransactionAsync` | Add helper for set-based cascades. | CT-TX, T-WS-006. | R2 |
| `ToPagedAsync` | Add shared paging with max page size. | CT-PAGE. | R2 |
| `IClockZoneResolver` | Add NodaTime resolver. | CT-TIME. | R3 |
| `Hosting:Role` | Add api/worker/all composition. | T-WRK-007. | R2 |
| OpenAPI snapshot | Regenerate after every route/status change. | CT-OPENAPI. | R2–R4 |
| Architecture tests | Extend AT-06, AT-07 and add AT-10…AT-15. | `tests/Architecture`. | R2 |
| Feature flags | Add flags in §13.3, default off. | Flag-off route tests. | R2 |

## E.3 Identity slice retrofit

| R1 slice | Retrofit | Tests | Release |
| --- | --- | --- | --- |
| `RegisterUser` | Accept optional `invitationToken`; write `AccountRegistered` audit; route confirmation through `IEmailQueue`; preserve invitation context. | T-IAM-001/003; T-WS-009. | R2 |
| `ConfirmEmail` | Audit `EmailConfirmed`; remain idempotent; reject another user's token. | T-IAM-004. | R2 |
| `Login` | Write `LoginSucceeded`/`LoginFailed`; create `user_sessions` row with `sid`; enforce disabled status. | T-IAM-006/016. | R2 |
| `Logout` | Revoke `sid`; audit `SessionRevoked`; idempotent. | T-IAM-013. | R2 |
| `RequestPasswordReset` | Always `202`; queue reset email; audit without email. | T-IAM-010. | R2 |
| `ResetPassword` | Revoke all sessions; rotate stamp; audit; mandatory email. | T-IAM-010. | R2 |
| `ChangePassword` | Revoke other sessions; keep current; audit; mandatory email. | T-IAM-009. | R2 |
| `GetCurrentUser` | Include `sessionId`/`globalRoles` only if the contract is extended; never secrets. | T-IAM-019. | R2 |
| `GetAntiforgeryToken` | Keep; ensure the cookie/header names match `Identity:Antiforgery*`. | CT-CSRF. | R2 |
| `ResendEmailConfirmation` (new in R2, not R1) | Add audit/queue, generic `202`. | T-IAM-005. | R2 |

**Session rule:** every login issues a `user_sessions` row, every request validates `sid`/security stamp, and any security-sensitive change revokes the appropriate rows in the same transaction. A disabled user's existing cookie must fail on the next request, not at the next login.

## E.4 Todo slice retrofit

| R1 slice | Retrofit | Tests | Release |
| --- | --- | --- | --- |
| `CreateTodo` | Accept `workspaceId`/`categoryId`; authorize via `IWorkspaceAccess`; reject archived workspace; validate category scope; write `TodoCreated`. | T-TODO-001/002/003. | R2 |
| `GetTodo` | Use `GetAsync`; `View != Allowed` → `404`; keep ETag. | T-TODO-004/005. | R2 |
| `GetTodos` | Start from `VisibleTo`; add `scope`, `workspaceId`, `state`, multi-value status/priority, `overdue`, category, tags, `assignedToMe`; keep search/sort/paging deterministic. | T-TODO-005/012/013; CT-PAGE. | R2 |
| `UpdateTodo` | Use `GetAsync`; archived checks; immutable workspace; category scope; reminder hook; `TodoUpdated` with names only; ETag. | T-TODO-006/007/008. | R2/R3 |
| `CompleteTodo` | Use `GetAsync`; idempotent `bool`; `TodoCompleted`; skip reminders; notify watchers; `AfterCompletion` next occurrence. | T-TODO-009; T-COL-010; T-SCH-006. | R2/R3 |
| `ReopenTodo` | Use `GetAsync`; idempotent; `TodoReopened`; reinstate reminders. | T-TODO-009; T-SCH-011. | R2/R3 |
| `DeleteTodo` | Use `GetAsync`; workspace Owner/Admin or own; `TodoDeleted`; skip reminders; ETag not required. | T-TODO-010; T-SCH-011. | R2/R3 |
| `RestoreTodo` | Allow deleter/personal owner/workspace Owner/Admin; 30-day window; `TodoRestored`; reinstate reminders. | T-TODO-010. | R2/R3 |
| `GetTodo`/`GetTodos` soft-delete | Ensure deleted rows are hidden except the allow-listed views. | CT-SOFT. | R2 |
| All todo handlers | No actor/owner identity from request body. | AT-06. | R2 |

**Non-negotiable:** after the retrofit there is exactly one todo authorization path. A code search must show no personal-owner-only check outside `TodoAccess` and the allow-listed retention/restore logic.

## E.5 R1 regression suite

The following must remain green after every retrofit PR:

| Area | Tests |
| --- | --- |
| Registration/confirmation | T-IAM-001/002/004. |
| Login/logout/session | T-IAM-006/013; R1 cookie/session tests. |
| Password reset/change | T-IAM-009/010. |
| Current user/antiforgery | R1 current-user test; CT-CSRF. |
| Todo CRUD | T-TODO-001/004/006/007/009/010. |
| Todo list/search/filter/sort/page | T-TODO-012/013; CT-PAGE. |
| Restore/delete | T-TODO-010; CT-SOFT. |
| Architecture | AT-01…AT-15. |
| OpenAPI snapshot | CT-OPENAPI. |
| Security sweep | CT-AUTHZ, CT-IDOR, CT-SECRET. |

## E.6 Retrofit defects to watch for

| Defect | Symptom | Fix |
| --- | --- | --- |
| `VisibleTo` omitted from one list | Personal todos appear for another user or workspace leaks. | CT-IDOR and AT-13; fix the base query, not the filter. |
| `GetAccess` still used | R1 path returns `403` where workspace should return `404`. | Replace with `GetAsync`; remove `GetAccess` at the end of the release. |
| Activity written on repeated complete | Duplicate history and notifications. | Use the `bool` return; side effects only on `true`. |
| Reminder hook called before save | Worker sees the old due date. | Call the hook after the entity change, before the single save. |
| Audit write saves separately | Partial state on failure. | Writers never save; the slice saves once. |
| Session revocation only on next login | Disabled/revoked user keeps access. | Validate `sid`/stamp per request; revoke in the same transaction. |
| Workspace id accepted on update | Todo moves tenant. | Reject with `400 workspace_immutable`. |
| Category from another scope accepted | Cross-tenant data reference. | Validate scope; `400 category_scope_mismatch`. |
| Archived todo still mutable | Data changes after archive. | Reject mutating operations with `409 todo_archived`. |
| Hidden resource returns 403 | Confirms existence. | `Hidden` → `404`; `Denied` only for visible resources. |

## E.7 Sign-off

| Role | Confirms |
| --- | --- |
| Backend lead | All rows in E.2–E.4 checked; one authorization path; AT-01…AT-15 green. |
| QA lead | R1 regression and CT suites green; OpenAPI snapshot reviewed. |
| Security reviewer | Hidden-resource behaviour, antiforgery coverage, IDOR sweep, no secrets in logs. |
| Product owner | Appendix D statuses accepted; R2 scope matches the release note. |
| Operations | Migrations, feature flags, rollback rehearsal and alerts verified. |

---

**End of specification.**
