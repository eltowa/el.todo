# Frontend hardening audit (Task 12)

Date: 2026-12-02
Scope: `web/` — the Vue 3 SPA.

## 1. Internationalisation and Intl formatting

- **Catalogue**: `src/shared/i18n/messages.ts` holds the `en` message catalogue with typed keys
  (`MessageKey`). `translate(key, params, locale)` interpolates `{placeholders}` and falls back
  to English for unknown locales/keys.
- **Runtime config**: `src/shared/i18n/index.ts` exposes `configureI18n(locale, timeZone)`,
  `t(key, params)`, `formatDate`, `formatDateTime` and `formatNumber`. The formatters use
  `Intl.DateTimeFormat` / `Intl.NumberFormat` with the configured locale and IANA time zone, and
  fall back to `en` / `UTC` when the profile values are empty.
- **Wiring**: `AppShell.vue` calls `configureI18n(user.locale, user.timeZoneId)` when the signed-in
  user loads, and uses `t()` for the app name, primary-nav labels, user-menu items, the
  notifications link and the account-menu label.
- **Dates**: raw `new Date(x).toLocaleString()/toLocaleDateString()` calls were replaced with
  `formatDateTime`/`formatDate` in 9 views (todos list/detail/assigned, workspaces + invitations,
  notifications, profile, admin users, admin audit). Timestamps now render in the user's locale
  and time zone.
- **Tests**: `src/shared/i18n/i18n.spec.ts` covers translation, interpolation, locale fallback,
  time-zone conversion (`Asia/Ho_Chi_Minh` → `07:00`), the `en`/`UTC` fallback and number
  formatting.

## 2. Accessibility

- **Landmarks**: `<nav aria-label="Primary">`, a single `<main id="main-content" tabindex="-1">`,
  and a `<header>`.
- **Skip link**: a visually hidden “Skip to content” link becomes visible on focus and moves focus
  to `<main>`.
- **Current page**: the active primary-nav link sets `aria-current="page"`.
- **Form fields**: every input is wrapped in a labelled `<label>` or carries `aria-label`; numeric
  fields use `InputNumber` with bounds.
- **Async regions**: `AsyncSection` renders `aria-busy="true"` with an `aria-live="polite"` region
  while loading, and `EmptyState`/`ErrorState` use `role="status"`/`role="alert"`.
- **Dialogs and menus**: PrimeVue `Dialog`/`Menu` provide focus trapping and Escape-to-close.
- **Focus visibility**: a single `:focus-visible` rule draws a token-driven focus ring
  (`--color-focus-ring`) everywhere.
- **Contrast**: colour comes from semantic tokens with a light and dark ramp; text uses
  `--color-text`/`--color-text-muted` on `--color-surface`/`--color-surface-raised`.

## 3. Loading, empty, error and success states

Every data view renders through `AsyncSection`, which provides a skeleton loading state, an empty
state with a primary action, an inline error with retry (including the correlation id), and the
success path. Slices covered: dashboard/trends, todos list, todo detail (subtasks, comments,
activity, reminders, members, tags), assigned feed, workspaces list, workspace tabs (members,
invitations, reports, audit), organization (categories, tags), notifications inbox and
preferences, profile and sessions, admin users and audit/email.

## 4. Verification

```
npm run typecheck   # vue-tsc --noEmit — no errors
npm run test        # 10 files, 24 tests passed
npm run build       # vite build — succeeded
```

## 5. Access control and planning surfaces (refinement)

- **Custom roles**: `features/workspaces/WorkspaceRolesView.vue` lists built-in and
  custom roles and edits a custom role's permission set through a checkbox matrix.
- **Projects and milestones**: `features/planning/ProjectsView.vue` and
  `ProjectDetailView.vue` create/list projects and manage milestones with progress.
- **Cycles**: `features/planning/CyclesView.vue` creates and removes time-boxed
  cycles with a progress bar.
- **Saved views and favorites**: `features/planning/SavedViewsView.vue` lists saved
  filters and starred entities.
- **API hooks**: `features/planning/queries.ts` covers projects, milestones, cycles,
  todo relations, todo planning, saved views, favorites, workspace roles, member
  permissions, role assignment and grant replacement.
- **Todo detail**: `TodoDetailView.vue` gained a **Planning** tab (project,
  milestone, cycle and estimate, plus relation list/add/remove) backed by
  `useSetTodoPlanningMutation` and the relation hooks.
- **Member permissions**: `WorkspaceView.vue` members tab gained a **Permissions**
  dialog that shows a member's effective permissions and lets an admin set the base
  role, a custom role and per-permission `Inherit`/`Grant`/`Deny` overrides.
- The planning hooks and `useWorkspaceMembersQuery` accept refs (`MaybeRefOrGetter`)
  so they react when the workspace/todo loads (previously the members query was
  disabled for the lifetime of a freshly-loaded todo detail).
- All new views use `AsyncSection` (loading/empty/error), `formatDate`/`formatDateTime`
  for locale/time-zone-aware dates, and labelled inputs.

## 6. Known gaps (documented, not blocking)

- Only English strings are catalogued; additional locales need sibling records in `messages.ts`.
- A few `aria-label`s inside table action buttons are still literal English (labels are short and
  context is provided by the row); moving them into the catalogue is a follow-up.
- End-to-end tests against the running API are not part of this SPA gate; the component tests stub
  `fetch` against the documented contract.
