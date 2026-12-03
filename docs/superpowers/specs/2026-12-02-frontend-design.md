# el.todo Web Frontend — Design Specification

Status: proposed
Date: 2026-12-02
Scope: the `web/` Vue SPA that consumes the `el.todo` API.

## 1. Intent

Deliver the product's user interface: a Vue 3 single-page application that lets a person
register, sign in, manage personal todos, collaborate in workspaces, organise work,
schedule reminders and recurrence, read notifications and reports, administer the platform,
and manage their own account and security — against the 85 routes the API already exposes.

The UI contains **no business rules the server does not enforce**. It may hide actions a
role cannot perform (for a better experience) but must treat the API as the authority: a
hidden action still returns 404/403 from the server, and the UI must surface that safely.

## 2. Goals

- One SPA, feature-sliced to mirror the backend areas (Identity, Todos, Workspaces,
  Collaboration, Organization, Scheduling, Notifications, Reporting, Admin, Platform).
- First-party cookie authentication with CSRF, same-site as the API.
- A design-token system that produces both CSS variables and a PrimeVue theme preset, with
  light and dark themes.
- Every feature slice ships loading, empty, error and success states, and is keyboard
  accessible.
- Type-safe API access generated from the OpenAPI contract.
- Testable: unit tests for logic and component tests for slices; the SPA builds and
  type-checks in CI.

## 3. Non-goals

- Server rendering / SEO (no Nuxt). The SPA is a private application behind auth.
- Re-implementing authorization or validation already done by the API.
- Offline-first sync. Server state is cached, not persisted for offline use.
- Mobile native apps.
- Real-time push (SignalR) — notifications are polled.

## 4. Anti-goals

- A store that mirrors the entire server database in Pinia.
- Fetching with `fetch` scattered across components; all server state goes through the API
  client and TanStack Query.
- Hard-coded colours, spacing or typography in components; everything uses tokens.
- Screens that render raw error objects, stack traces or internal ids.

## 5. Constraints

| Constraint | Value |
| --- | --- |
| Framework | Vue 3 (`<script setup>`, Composition API) |
| Language | TypeScript, `strict` |
| Build | Vite |
| Routing | Vue Router 4 (history mode) |
| Server state | TanStack Query for Vue |
| Client/UI state | Pinia (session, active workspace, UI preferences only) |
| Components | PrimeVue 4 with a custom preset |
| Icons | PrimeIcons |
| Tests | Vitest + @vue/test-utils (+ MSW-style fetch mock) |
| Auth | First-party `__Host-todo.auth` cookie; no JWT |
| CSRF | `GET /api/v1/auth/antiforgery` → `X-XSRF-TOKEN` header on every mutating call |
| API base | `/api/v1` (same origin in production; Vite proxy in dev) |
| Node | 20+ |

## 6. Approaches considered

**A. Feature-sliced SPA with TanStack Query + thin Pinia (chosen).** Each feature owns its
`api.ts`, query/mutation composables, components and tests. TanStack Query caches server
state and handles loading/error/refetch; Pinia holds only session, the active workspace and
UI preferences. This matches SAD v2 §12, keeps components small, and makes cache
invalidation explicit. Trade-off: more files and a learning curve for the query cache.

**B. Single global Pinia store mirroring the API.** Simpler to start, but the store becomes
a second source of truth, invalidation is manual and error-prone, and it diverges from the
documented architecture. Rejected.

**C. Nuxt / SSR.** Adds a Node server, hydration and cookie-forwarding complexity for an
authenticated private app that gains nothing from SEO. Rejected.

## 7. System design

### 7.1 Runtime shape

```
Browser ── same origin ──►  Static SPA (web/dist)  +  /api/v1  ──►  el.todo API
                                        │                              │
                                        └── cookie __Host-todo.auth ───┘  (HttpOnly, SameSite=Lax)
```

In development Vite serves the SPA and proxies `/api` to the API (default
`https://localhost:7141`) so the cookie stays first-party. In production a reverse proxy
serves `web/dist` and `/api` under one site.

### 7.2 Folder layout

```
web/
├── index.html
├── package.json
├── tsconfig.json
├── vite.config.ts
├── src/
│   ├── main.ts
│   ├── App.vue
│   ├── app/                     # app shell, router, providers
│   │   ├── router.ts
│   │   ├── guards.ts
│   │   └── AppShell.vue
│   ├── shared/
│   │   ├── api/                 # client, csrf, error mapping, types
│   │   ├── auth/                # session store + current-user query
│   │   ├── ui/                  # layout primitives, states, toasts
│   │   ├── tokens/              # design tokens + theme preset + css vars
│   │   ├── i18n/                # messages + formatters
│   │   └── util/                # dates, paging, etc.
│   ├── features/
│   │   ├── auth/                # login, register, confirm, reset, mfa, sessions
│   │   ├── todos/               # list, editor, lifecycle, subtasks, tags, ...
│   │   ├── workspaces/          # list, settings, members, invitations, reports
│   │   ├── organization/        # categories, tags
│   │   ├── notifications/
│   │   ├── reporting/
│   │   ├── profile/
│   │   └── admin/
│   └── styles/                  # global css, tokens.css
└── tests/                       # vitest setup
```

Each feature slice keeps its API calls, composables, components and tests together. A slice
never imports another slice's internals; shared code lives in `shared/`.

### 7.3 Routing

- `/login`, `/register`, `/confirm-email`, `/forgot-password`, `/reset-password`,
  `/mfa`, `/auth/callback` — public.
- Everything else requires a session (`requiresAuth`).
- Workspace-scoped routes carry `:workspaceId` and resolve the active workspace from the
  route; a route guard fetches `/workspaces/{id}/me` and stores the resolved permissions.
- Admin routes require a global role; the guard checks the session's roles and hides the
  nav entry, but the server still enforces 403.
- A `NotFound` catch-all.

### 7.4 Auth and CSRF

1. On boot, `GET /api/v1/me` establishes the session (cookie). A 401 means anonymous.
2. Before any mutating call, the API client ensures an antiforgery token: it calls
   `GET /api/v1/auth/antiforgery` once and sends `X-XSRF-TOKEN` on `POST/PUT/PATCH/DELETE`.
3. A 401 from any call clears the session store and redirects to `/login` preserving the
   intended route.
4. 403/404/409/410/413/429 are mapped from the RFC 9457 problem `code` to user-facing
   messages; `correlationId` is shown in an expandable details area, never the stack.

### 7.5 Server state and caching

- One `QueryClient`; queries are keyed by feature (`['todos','list',params]`,
  `['workspace',id,'members']`).
- Mutations invalidate the affected keys and update the cache optimistically where the
  change is cheap and reversible (complete/reopen, mark-read).
- List endpoints use the API paging contract (`page`, `pageSize` ≤ 100); tables expose
  server paging.

### 7.6 Error, loading and empty states

Every data view has: skeleton loading, an empty state with a primary action, an inline
error with retry, and a success path. These are shared components (`AsyncSection.vue`,
`EmptyState.vue`, `ErrorState.vue`) used by all slices.

### 7.7 Accessibility

- Semantic landmarks, labelled form fields, visible focus rings from tokens.
- Dialogs and menus from PrimeVue (focus trap, escape to close).
- Status changes announced via `aria-live` (toasts and inline messages).
- Colour contrast verified for both themes against WCAG AA.

### 7.8 Internationalisation

- A `messages` catalogue (English first) with a tiny `t()` helper; dates/times formatted
  with `Intl` in the user's `timeZoneId` and `locale` from the profile.
- No string concatenation for user-facing sentences; placeholders only.

### 7.9 Testing

- Vitest unit tests for stores, formatters, the API client and error mapping.
- Component tests for each feature's primary form/list using a mocked API client.
- `npm run typecheck` (`vue-tsc --noEmit`) and `npm run build` are part of the gate.

## 8. Token design

Tokens are defined once in TypeScript and emitted as CSS custom properties; the same values
feed a PrimeVue preset so third-party components match first-party ones.

### 8.1 Layers

1. **Primitives** — raw values, no meaning: a neutral ramp, a brand ramp, and status ramps.
2. **Semantic tokens** — meaning, referencing primitives: `surface`, `surface-raised`,
   `border`, `text`, `text-muted`, `primary`, `on-primary`, `focus-ring`, `success`,
   `warning`, `danger`, `info`.
3. **Component tokens** — a few composites (`button.radius`, `card.shadow`) for the shell.

### 8.2 Scales

| Group | Tokens |
| --- | --- |
| Colour | neutral 0–1000, brand 50–900, success/warning/danger/info 50–900 |
| Space | `space-0`…`space-12` (4 px base: 0,2,4,8,12,16,20,24,32,40,48,64) |
| Radius | `radius-none/sm/md/lg/xl/full` |
| Type | family (sans/mono), size `xs`–`3xl`, weight 400/500/600/700, line-height tight/normal/relaxed |
| Elevation | `shadow-0`…`shadow-3` |
| Motion | `duration-fast/base/slow`, `ease-standard/emphasized` |
| Z-index | `z-base/dropdown/sticky/overlay/modal/toast` |

### 8.3 Themes

Light is the default (`:root`); dark is applied via `[data-theme="dark"]`. Semantic tokens
are the only thing components reference, so a theme swap re-skins the whole app.

### 8.4 PrimeVue mapping

`shared/tokens/prime-preset.ts` maps the semantic tokens onto PrimeVue's preset token API
(primary colour ramp, surface ramp, content/border/overlay tokens, focus ring, form field
tokens). PrimeVue components are then styled by the same source of truth, and switching the
theme toggles PrimeVue's dark scheme.

## 9. Feature catalogue (mapped to API routes)

| Area | Screens / slices | API |
| --- | --- | --- |
| Auth | login (+MFA), register, confirm email, resend, forgot/reset password, external callback | `/auth/*`, `/me` |
| Todos | list + filters/search/paging, create, editor, complete/reopen, delete/restore, archive/unarchive, subtasks + reorder, tags, category, assignees, comments, activity, watchers, recurrence, reminders, bulk | `/todos*` |
| Workspaces | list, create, settings, archive, delete, transfer ownership, members, roles, invitations (invite/cancel/resend/accept/reject/preview), leave, audit, dashboard, member summary | `/workspaces*`, `/invitations/*`, `/me/invitations` |
| Organization | categories CRUD, tags CRUD | `/categories*`, `/tags*` |
| Notifications | inbox, unread count, mark read/read-all, preferences | `/notifications*` |
| Reporting | personal dashboard, trends, CSV export | `/dashboard*`, `/reports/todos.csv` |
| Profile | profile, preferences, password, email change/confirm, MFA setup/enable/disable/recovery codes, sessions, account deletion | `/me/*` |
| Admin | user search/details, disable/reactivate, roles, audit events, email deliveries | `/admin/*` |

## 10. Definition of done for a slice

1. Typed API function in the slice's `api.ts`.
2. Query/mutation composable with cache keys and invalidation.
3. Component(s) with loading, empty, error and success states.
4. Keyboard accessible; labels and `aria-live` where status changes.
5. Uses tokens only — no hard-coded colour/spacing/type.
6. Unit/component test where the slice has logic.
7. `npm run typecheck` and `npm run build` pass; changes staged, not committed.

## 11. Open decisions (builder's calls)

- OD-F1: Icons via PrimeIcons (bundled) — simplest, matches PrimeVue.
- OD-F2: No component library beyond PrimeVue (no Tailwind) — tokens + scoped CSS.
- OD-F3: CSV export downloads via an authenticated `fetch` blob rather than a plain link,
  so the cookie and error handling stay consistent.
- OD-F4: Poll unread count every 30 s while authenticated (matches the API note).
