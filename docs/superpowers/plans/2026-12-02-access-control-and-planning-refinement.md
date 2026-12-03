# Access control refinement + Linear-like planning — implementation plan

Date: 2026-12-02
Spec: `docs/superpowers/specs/2026-12-02-access-control-and-planning-refinement-design.md`
Method: TDD, API-first, add-on files only, stage (no commits).

## Global rules

- One slice per folder under `Features/<Area>/<Slice>` with a nested `IEndpoint`.
- Domain aggregates: private ctor, `ErrorOr<T>` factory, mutators throwing
  `InvalidOperationException` on invalid transitions, `uint Version` (`xmin`).
- New EF configuration per aggregate, registered in `AppDbContext.OnModelCreating`.
- Run the gate after every task; never leave a red tree.
- Gate:
  ```
  dotnet build el.todo.slnx --no-restore --verbosity quiet
  dotnet test tests/Unit/Unit.csproj --no-restore --verbosity quiet
  dotnet test tests/Architecture/Architecture.csproj --no-restore --verbosity quiet
  DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --no-restore --verbosity quiet
  ```

## Module 1 — Access control (custom roles, grants, assignments)

### Task 1 — Effective permission resolver (pure, unit-tested)
- Add `src/Api/Services/Workspaces/EffectivePermissions.cs`:
  `Resolve(WorkspaceRole baseRole, IReadOnlyCollection<WorkspacePermission> custom,
  IReadOnlyDictionary<WorkspacePermission, GrantEffect> grants, WorkspacePermission p)`.
- `GrantEffect` enum `Grant | Deny`.
- Owner ⇒ always true. Otherwise base ∪ custom, then Deny removes, Grant adds.
- Tests `tests/Unit/Security/EffectivePermissionsTests.cs`.

### Task 2 — Domain: custom role + grants
- `Domain/Workspaces/WorkspaceCustomRole.cs`: `Create`, `Update`, `Rename`.
- `Domain/Workspaces/WorkspaceMemberGrant.cs`: value object factory.
- `Domain/Workspaces/GrantEffect.cs`.
- `WorkspaceMember`: add `CustomRoleId` + `AssignCustomRole(Guid?, now)`.
- Tests in `tests/Unit/Domain/WorkspaceAccessTests.cs`.

### Task 3 — Persistence + migration
- `WorkspaceCustomRoleConfiguration`, `WorkspaceMemberGrantConfiguration`; extend
  `WorkspaceMemberConfiguration` with `custom_role_id`.
- Register DbSets + configs in `AppDbContext`.
- `dotnet ef migrations add WorkspaceAccessControl`.

### Task 4 — Resolver wiring
- Extend `Membership` record with `CustomRoleId` and effective permission inputs.
- `WorkspaceAccess.GetMembershipAsync` loads custom-role permissions + grants.
- `WorkspaceAccess.Has` delegates to `EffectivePermissions.Resolve`.
- Keep `RolePermissions` untouched; update unit tests.

### Task 5 — Slices: roles
- `Features/Workspaces/WorkspaceAccessControl/WorkspaceRoles.cs`:
  List/Create/Update/Delete custom roles, escalation guard, audit.

### Task 6 — Slices: member permissions + assignment + grants
- `Features/Workspaces/WorkspaceAccessControl/MemberPermissions.cs`:
  GetMemberPermissions, AssignMemberRole, ReplaceMemberGrants.
- Extend `GET /workspaces/{id}/me` with `customRoleId`, `grants`.

### Task 7 — Integration tests for Module 1
- `tests/Integration/Features/Workspaces/WorkspaceAccessControlTests.cs`.

## Module 2 — Linear-like planning

### Task 8 — Projects + milestones
- Domain `Domain/Planning/Project.cs`, `ProjectMilestone.cs`, `ProjectStatus.cs`.
- Slices `Features/Planning/Projects/*`, `Milestones/*`.
- `TodoItem.ProjectId`/`MilestoneId` set via `PATCH /todos/{id}`.

### Task 9 — Cycles
- Domain `Domain/Planning/Cycle.cs`; slices `Features/Planning/Cycles/*`.
- `TodoItem.CycleId`.

### Task 10 — Relations
- Domain `Domain/Planning/TodoRelation.cs`, `TodoRelationType.cs`.
- Slices `Features/Planning/Relations/*`; reverse-relation symmetry on read.

### Task 11 — Estimate
- `TodoItem.Estimate`; `PATCH /todos/{id}` field; expose in todo responses.

### Task 12 — Saved views + favorites
- Domain `Domain/Planning/SavedView.cs`, `Favorite.cs`.
- Slices `Features/Planning/SavedViews/*`, `Features/Planning/Favorites/*`.

### Task 13 — Migration + integration tests for Module 2.

## Module 3 — Frontend add-ons

### Task 14 — API types + query hooks for the new surfaces.
### Task 15 — `WorkspaceRolesView.vue` + member permissions dialog.
### Task 16 — `ProjectsView.vue` / `ProjectDetailView.vue` / `CyclesView.vue`.
### Task 17 — `TodoRelations.vue`, saved views, favorites in the shell.
### Task 18 — Frontend gate: typecheck / test / build; hardening audit update.

## Status

| Task | Area | Status |
| --- | --- | --- |
| 1 | Effective permission resolver | ✅ done |
| 2 | Custom role + grant domain | ✅ done |
| 3 | Persistence + migration | ✅ done |
| 4 | Resolver wiring | ✅ done |
| 5 | Role slices | ✅ done |
| 6 | Member permissions/assignment/grants slices | ✅ done |
| 7 | Module 1 integration tests | ✅ done |
| 8 | Projects + milestones | ✅ done |
| 9 | Cycles | ✅ done |
| 10 | Relations | ✅ done |
| 11 | Estimate + todo planning endpoint | ✅ done |
| 12 | Saved views + favorites | ✅ done |
| 13 | Migration + integration tests | ✅ done |
| 14 | API types + query hooks | ✅ done |
| 15 | Roles view + member permissions | ✅ done |
| 16 | Projects / project detail / cycles views | ✅ done |
| 17 | Relations, saved views, favorites surfaces | ✅ done |
| 18 | Frontend gate | ✅ done |

Module 1 gate: build 0 errors, Unit 188/188, Architecture 9/9, Integration (Category=WorkspaceAccessControl) 2/2.
Module 2 gate: build 0 errors, Unit 188/188, Architecture 9/9, Integration 131/131, OpenAPI snapshot 103 paths.
Module 3 gate: `npm run typecheck` clean, `npm run test` 26/26, `npm run build` succeeds.
