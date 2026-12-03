# Access control refinement + Linear-like planning — design

Date: 2026-12-02
Status: approved (directive: implement API-first, then frontend, add-on files)
Supersedes nothing; extends `2026-12-02-remaining-api-modules-design.md`.

## 1. Intent

The API already has a complete, working workspace authorization model: four fixed
roles (`Owner`, `Admin`, `Member`, `Guest`) mapped to a static `WorkspacePermission`
set by `RolePermissions`. The TTD explicitly notes that *"Changing a role's
permissions is a code change with no data migration."*

This refinement makes authorization **data-driven and per-member**:

1. **Custom roles** — a workspace can define named roles with an arbitrary set of
   the existing permissions (role-based access control, RBAC).
2. **Per-member grants** — a member can be granted or denied individual permissions
   on top of their role (claim-based access control). Grants are the escape hatch for
   one-off exceptions ("let this guest edit *this* project").
3. **Role assignments** — a member is assigned either a built-in role or a custom
   role; the assignment is auditable.

It then adds the planning features a Linear-like tool has beyond the current state:

4. **Projects & milestones** — group todos into deliverables with a lead, status and
   target date; milestones mark checkpoints inside a project.
5. **Cycles** — time-boxed sprints per workspace with a start and end date.
6. **Todo relations** — `Blocks`, `BlockedBy`, `RelatesTo`, `Duplicates`.
7. **Estimate** — story-point/estimate value on a todo.
8. **Favorites** — star workspaces, projects, cycles and saved views.
9. **Saved views** — a named, persisted filter preset per user (FR-TODO-048).

## 2. Goals / non-goals

**Goals**

- Keep the existing built-in role matrix byte-for-byte compatible; it becomes the
  default when no custom role or grant applies.
- Resolve *effective* permissions in one place (`IWorkspaceAccess.Has`) so every
  slice that already checks a permission automatically honours custom roles/grants.
- Everything is auditable (`WorkspaceAuditType` entries) and concurrency-safe
  (`xmin` ETag on mutable aggregates).
- Add-on files only: new domain types, new configurations, new slices, new migration.
  No existing endpoint changes shape except `GET /workspaces/{id}/me`, which gains
  `grants` and `customRoleId` fields (additive).

**Non-goals / anti-goals**

- No global-role change; global roles stay code-defined (PlatformAdministrator etc.).
- No org-wide role inheritance across workspaces.
- No change to `ITodoAccess` semantics beyond reading effective permissions.
- Do not let a custom role or grant exceed the granting actor's own permissions
  (no privilege escalation): the actor must themselves hold every permission they
  grant.

## 3. Authorization model

### 3.1 Effective permission

For an active membership in a non-deleted workspace:

```
effective = base(role)                              // RolePermissions (unchanged)
          ∪ customRole.permissions                  // when member.customRoleId is set
          ± grants                                  // Deny wins over Grant
```

- `Owner` is absolute: the owner always resolves to every permission, and grants can
  never remove an owner permission.
- A `Deny` grant removes a permission that the role/custom role would otherwise give.
- A `Grant` adds a permission the role/custom role does not give.
- Archived-workspace rules are applied after resolution exactly as today (reads only,
  owner keeps delete).

### 3.2 Privilege-escalation guard

When an actor creates/updates a custom role or sets grants, every permission in the
payload must be one the actor currently holds (`IWorkspaceAccess.Has`). `Owner`
bypasses the check because it holds everything.

### 3.3 Built-in vs custom roles

`WorkspaceRole` (enum) stays the membership's *base* role. A custom role is an
additive layer, so a member is always `(baseRole, optionalCustomRole, grants)`.
This preserves `WorkspaceMember.ChangeRole` and the "one active Owner" invariant.

## 4. Data model (new tables, schema `app`)

```sql
CREATE TABLE app.workspace_custom_roles (
  id            uuid PRIMARY KEY,
  workspace_id  uuid NOT NULL REFERENCES app.workspaces(id) ON DELETE RESTRICT,
  name          text NOT NULL,          -- 1..50, unique per workspace (case-insensitive)
  description   text NULL,              -- <= 200
  permissions   text[] NOT NULL,        -- subset of WorkspacePermission names
  is_system     boolean NOT NULL DEFAULT false,   -- reserved for future presets
  created_at    timestamptz NOT NULL,
  updated_at    timestamptz NOT NULL,
  xmin          xid
);
CREATE UNIQUE INDEX ux_wcr_name ON app.workspace_custom_roles (workspace_id, lower(name));

ALTER TABLE app.workspace_members
  ADD COLUMN custom_role_id uuid NULL REFERENCES app.workspace_custom_roles(id) ON DELETE SET NULL;

CREATE TABLE app.workspace_member_grants (
  id                 uuid PRIMARY KEY,
  workspace_id       uuid NOT NULL REFERENCES app.workspaces(id) ON DELETE RESTRICT,
  member_user_id     uuid NOT NULL REFERENCES app.asp_net_users(id) ON DELETE RESTRICT,
  permission         text NOT NULL,
  effect             text NOT NULL,     -- 'Grant' | 'Deny'
  granted_by_user_id uuid NULL REFERENCES app.asp_net_users(id) ON DELETE SET NULL,
  created_at         timestamptz NOT NULL,
  updated_at         timestamptz NOT NULL
);
CREATE UNIQUE INDEX ux_wmg ON app.workspace_member_grants (workspace_id, member_user_id, permission);
```

Planning tables:

```sql
CREATE TABLE app.projects (
  id uuid PRIMARY KEY, workspace_id uuid NOT NULL, name text NOT NULL, description text NULL,
  status text NOT NULL,      -- Planned | Started | Paused | Completed | Cancelled
  lead_user_id uuid NULL, target_date date NULL, color text NULL,
  created_at timestamptz NOT NULL, updated_at timestamptz NOT NULL, xmin xid
);
CREATE TABLE app.project_milestones (
  id uuid PRIMARY KEY, project_id uuid NOT NULL, name text NOT NULL, description text NULL,
  target_date date NULL, status text NOT NULL, created_at timestamptz NOT NULL, updated_at timestamptz NOT NULL, xmin xid
);
CREATE TABLE app.cycles (
  id uuid PRIMARY KEY, workspace_id uuid NOT NULL, name text NOT NULL,
  starts_on date NOT NULL, ends_on date NOT NULL, created_at timestamptz NOT NULL, updated_at timestamptz NOT NULL, xmin xid
);
CREATE TABLE app.todo_relations (
  id uuid PRIMARY KEY, source_todo_id uuid NOT NULL, target_todo_id uuid NOT NULL,
  relation_type text NOT NULL,   -- Blocks | BlockedBy | RelatesTo | Duplicates
  created_by_user_id uuid NULL, created_at timestamptz NOT NULL
);
CREATE TABLE app.saved_views (
  id uuid PRIMARY KEY, owner_user_id uuid NOT NULL, workspace_id uuid NULL, name text NOT NULL,
  filter text NOT NULL,   -- serialized filter (status/priority/tag/due/search/sort)
  created_at timestamptz NOT NULL, updated_at timestamptz NOT NULL, xmin xid
);
CREATE TABLE app.favorites (
  id uuid PRIMARY KEY, user_id uuid NOT NULL, entity_type text NOT NULL, entity_id uuid NOT NULL,
  created_at timestamptz NOT NULL
);

ALTER TABLE app.todo_items
  ADD COLUMN project_id uuid NULL,
  ADD COLUMN milestone_id uuid NULL,
  ADD COLUMN cycle_id uuid NULL,
  ADD COLUMN estimate integer NULL;    -- >= 0
```

## 5. API surface (new routes, `/api/v1`)

Auth legend: **WS:perm** = workspace permission; **Self** = own data.

| Slice | Route | Auth | Notes |
| --- | --- | --- | --- |
| ListWorkspaceRoles | `GET /workspaces/{id}/roles` | WS:MembersView | built-in + custom |
| CreateWorkspaceRole | `POST /workspaces/{id}/roles` | WS:MembersManage | escalation-guarded |
| UpdateWorkspaceRole | `PATCH /workspaces/{id}/roles/{roleId}` | WS:MembersManage | ETag |
| DeleteWorkspaceRole | `DELETE /workspaces/{id}/roles/{roleId}` | WS:MembersManage | 409 if assigned |
| GetMemberPermissions | `GET /workspaces/{id}/members/{userId}/permissions` | WS:MembersView | effective + grants |
| AssignMemberRole | `PUT /workspaces/{id}/members/{userId}/role` | WS:MembersManage | built-in or custom |
| ReplaceMemberGrants | `PUT /workspaces/{id}/members/{userId}/grants` | WS:MembersManage | full replace |
| CreateProject | `POST /workspaces/{id}/projects` | WS:TodoCreate | |
| ListProjects | `GET /workspaces/{id}/projects` | WS:TodoView | paged |
| GetProject | `GET /workspaces/{id}/projects/{projectId}` | WS:TodoView | |
| UpdateProject | `PATCH /workspaces/{id}/projects/{projectId}` | WS:TodoUpdate | ETag |
| DeleteProject | `DELETE /workspaces/{id}/projects/{projectId}` | WS:TodoDelete | soft |
| CreateMilestone | `POST /workspaces/{id}/projects/{projectId}/milestones` | WS:TodoCreate | |
| ListMilestones | `GET /workspaces/{id}/projects/{projectId}/milestones` | WS:TodoView | |
| UpdateMilestone | `PATCH /.../milestones/{milestoneId}` | WS:TodoUpdate | |
| DeleteMilestone | `DELETE /.../milestones/{milestoneId}` | WS:TodoDelete | |
| CreateCycle | `POST /workspaces/{id}/cycles` | WS:TodoCreate | |
| ListCycles | `GET /workspaces/{id}/cycles` | WS:TodoView | |
| UpdateCycle | `PATCH /workspaces/{id}/cycles/{cycleId}` | WS:TodoUpdate | ETag |
| DeleteCycle | `DELETE /workspaces/{id}/cycles/{cycleId}` | WS:TodoDelete | |
| AddRelation | `POST /todos/{id}/relations` | Todo edit | same workspace |
| ListRelations | `GET /todos/{id}/relations` | Todo view | |
| RemoveRelation | `DELETE /todos/{id}/relations/{relationId}` | Todo edit | |
| SetEstimate | `PATCH /todos/{id}` (field) | Todo edit | estimate ≤ 100 |
| ListSavedViews | `GET /saved-views` | Self | |
| CreateSavedView | `POST /saved-views` | Self | |
| UpdateSavedView | `PATCH /saved-views/{id}` | Self | ETag |
| DeleteSavedView | `DELETE /saved-views/{id}` | Self | |
| ListFavorites | `GET /favorites` | Self | |
| AddFavorite | `PUT /favorites/{type}/{id}` | Self | idempotent |
| RemoveFavorite | `DELETE /favorites/{type}/{id}` | Self | |

`GET /workspaces/{id}/me` response gains `customRoleId` and `grants`.

## 6. Slices / implementation notes

- One folder per slice under `Features/<Area>/<Slice>` with a nested `IEndpoint`,
  matching the existing convention.
- Domain types expose `ErrorOr<T>` factories + mutation methods that throw
  `InvalidOperationException` on invalid transitions, mirroring `TodoItem`.
- New EF configurations mirror `WorkspaceMemberConfiguration` (string conversions,
  `xmin` token, `Restrict`/`SetNull` deletes, filtered unique indexes).
- `WorkspaceAccess.Has` calls a new pure `EffectivePermissions.Resolve(role,
  customRolePermissions, grants, permission)` helper so the resolver is unit-testable
  without a database.
- `WorkspaceAccess.GetMembershipAsync` is extended to also load the custom role's
  permissions and the member's grants (single query, projected).
- Audit: new `WorkspaceAuditType` values `RoleCreated`, `RoleUpdated`, `RoleDeleted`,
  `MemberGrantsChanged`; `MemberRoleChanged` already exists.

## 7. Frontend add-ons (after the API)

New files under `web/src/features/`:

- `workspaces/WorkspaceRolesView.vue` — list/create/edit/delete custom roles with a
  permission matrix.
- `workspaces/MemberPermissionsView.vue` — a member's effective permissions + grant
  toggles (integrated as a dialog from the members table).
- `planning/ProjectsView.vue`, `planning/ProjectDetailView.vue` — projects +
  milestones.
- `planning/CyclesView.vue` — cycles with a progress bar.
- `todos/TodoRelations.vue` — relation list/add on the todo detail.
- `views/SavedViewsView.vue`, and favorite toggles in the shell.
- `shared/api/types.ts` additions; `features/*/queries.ts` additions.

## 8. Risks

- **Escalation**: mitigated by the actor-holds-permission guard + tests.
- **Query filter interaction**: `TodoItem` has a global soft-delete query filter;
  relations/projects must not accidentally include deleted todos.
- **Migration**: new columns are nullable with no backfill, so the migration is
  additive and safe.
- **`VisibleTo`**: unchanged; custom roles never widen the list beyond membership
  because `VisibleTo` filters on membership, not permission.

## 9. Verification

- `dotnet build el.todo.slnx` — 0 warnings, 0 errors.
- Unit tests: new `EffectivePermissionsTests`, `WorkspaceRoleTests`, planning domain
  tests.
- Integration tests: role CRUD + assignment + grants end-to-end, escalation guard,
  projects/cycles/relations authorization, saved views/favorites.
- Architecture tests stay green.
- Frontend: `npm run typecheck`, `npm run test`, `npm run build`.
