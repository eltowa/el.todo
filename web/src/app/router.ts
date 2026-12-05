import { createRouter, createWebHistory, type RouteRecordRaw } from 'vue-router'
import { registerGuards } from './guards'

const routes: RouteRecordRaw[] = [
  {
    path: '/auth/callback',
    name: 'auth-callback',
    component: () => import('@/features/auth/AuthCallbackView.vue'),
    meta: { public: true },
  },
  {
    path: '/login',
    name: 'login',
    component: () => import('@/features/auth/LoginView.vue'),
    meta: { public: true },
  },
  {
    path: '/register',
    name: 'register',
    component: () => import('@/features/auth/RegisterView.vue'),
    meta: { public: true },
  },
  {
    path: '/confirm-email',
    name: 'confirm-email',
    component: () => import('@/features/auth/ConfirmEmailView.vue'),
    meta: { public: true },
  },
  {
    path: '/forgot-password',
    name: 'forgot-password',
    component: () => import('@/features/auth/ForgotPasswordView.vue'),
    meta: { public: true },
  },
  {
    path: '/reset-password',
    name: 'reset-password',
    component: () => import('@/features/auth/ResetPasswordView.vue'),
    meta: { public: true },
  },
  {
    path: '/',
    component: () => import('@/app/AppShell.vue'),
    children: [
      { path: '', redirect: { name: 'dashboard' } },
      {
        path: 'dashboard',
        name: 'dashboard',
        component: () => import('@/features/dashboard/DashboardView.vue'),
      },
      { path: 'todos', name: 'todos', component: () => import('@/features/todos/TodosView.vue') },
      {
        path: 'todos/:id',
        name: 'todo-detail',
        component: () => import('@/features/todos/TodoDetailView.vue'),
        props: true,
      },
      {
        path: 'assigned',
        name: 'assigned',
        component: () => import('@/features/todos/AssignedTodosView.vue'),
      },
      {
        path: 'workspaces',
        name: 'workspaces',
        component: () => import('@/features/workspaces/WorkspacesView.vue'),
      },
      {
        path: 'invitations',
        name: 'invitations',
        component: () => import('@/features/workspaces/InvitationsView.vue'),
      },
      {
        path: 'workspaces/:workspaceId',
        name: 'workspace',
        component: () => import('@/features/workspaces/WorkspaceView.vue'),
        props: true,
      },
      {
        path: 'workspaces/:workspaceId/projects',
        name: 'projects',
        component: () => import('@/features/planning/ProjectsView.vue'),
        props: true,
      },
      {
        path: 'workspaces/:workspaceId/projects/:projectId',
        name: 'project',
        component: () => import('@/features/planning/ProjectDetailView.vue'),
        props: true,
      },
      {
        path: 'workspaces/:workspaceId/cycles',
        name: 'cycles',
        component: () => import('@/features/planning/CyclesView.vue'),
        props: true,
      },
      {
        path: 'workspaces/:workspaceId/roles',
        name: 'workspace-roles',
        component: () => import('@/features/workspaces/WorkspaceRolesView.vue'),
        props: true,
      },
      {
        path: 'saved-views',
        name: 'saved-views',
        component: () => import('@/features/planning/SavedViewsView.vue'),
      },
      {
        path: 'organization',
        name: 'organization',
        component: () => import('@/features/organization/OrganizationView.vue'),
      },
      {
        path: 'notifications',
        name: 'notifications',
        component: () => import('@/features/notifications/NotificationsView.vue'),
      },
      {
        path: 'profile',
        name: 'profile',
        component: () => import('@/features/profile/ProfileView.vue'),
      },
      {
        path: 'admin/users',
        name: 'admin-users',
        component: () => import('@/features/admin/AdminUsersView.vue'),
        meta: { admin: true },
      },
      {
        path: 'admin/audit',
        name: 'admin-audit',
        component: () => import('@/features/admin/AdminAuditView.vue'),
        meta: { admin: true },
      },
    ],
  },
  {
    path: '/:pathMatch(.*)*',
    name: 'not-found',
    component: () => import('@/app/NotFoundView.vue'),
    meta: { public: true },
  },
]

export const router = createRouter({
  history: createWebHistory(),
  routes,
  scrollBehavior: () => ({ top: 0 }),
})

registerGuards(router)
