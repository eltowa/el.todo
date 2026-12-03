import { vi } from 'vitest'
import { mount } from '@vue/test-utils'
import { createPinia } from 'pinia'
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query'
import PrimeVue from 'primevue/config'
import ToastService from 'primevue/toastservice'
import { createRouter, createMemoryHistory, type RouteRecordRaw } from 'vue-router'
import { defineComponent, type Component } from 'vue'

const Dummy = defineComponent({ template: '<div />' })

const routes: RouteRecordRaw[] = [
  { path: '/', name: 'dashboard', component: Dummy },
  { path: '/login', name: 'login', component: Dummy },
  { path: '/register', name: 'register', component: Dummy },
  { path: '/confirm-email', name: 'confirm-email', component: Dummy },
  { path: '/forgot-password', name: 'forgot-password', component: Dummy },
  { path: '/reset-password', name: 'reset-password', component: Dummy },
  { path: '/todos', name: 'todos', component: Dummy },
  { path: '/todos/:id', name: 'todo-detail', component: Dummy },
  { path: '/assigned', name: 'assigned', component: Dummy },
  { path: '/workspaces', name: 'workspaces', component: Dummy },
  { path: '/workspaces/:workspaceId', name: 'workspace', component: Dummy },
  { path: '/workspaces/:workspaceId/projects', name: 'projects', component: Dummy },
  { path: '/workspaces/:workspaceId/projects/:projectId', name: 'project', component: Dummy },
  { path: '/workspaces/:workspaceId/cycles', name: 'cycles', component: Dummy },
  { path: '/workspaces/:workspaceId/roles', name: 'workspace-roles', component: Dummy },
  { path: '/saved-views', name: 'saved-views', component: Dummy },
  { path: '/invitations', name: 'invitations', component: Dummy },
  { path: '/organization', name: 'organization', component: Dummy },
  { path: '/notifications', name: 'notifications', component: Dummy },
  { path: '/profile', name: 'profile', component: Dummy },
  { path: '/admin/users', name: 'admin-users', component: Dummy },
  { path: '/admin/audit', name: 'admin-audit', component: Dummy },
  { path: '/:pathMatch(.*)*', name: 'not-found', component: Dummy },
]

export function jsonResponse(body: unknown, status = 200): Response {
  return new Response(body === undefined ? '' : JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  })
}

export function pageResponse<T>(
  items: T[] = [],
  extra: Record<string, unknown> = {},
): Record<string, unknown> {
  return {
    items,
    page: 1,
    pageSize: 25,
    total: items.length,
    totalPages: items.length ? 1 : 0,
    ...extra,
  }
}

/**
 * Stubs global fetch. Keys are URL substrings; the first match wins. Unmatched URLs
 * return an empty page with 200 so list views render their empty state.
 */
export function stubApi(
  overrides: Record<string, unknown> = {},
  statusFor: Record<string, number> = {},
): ReturnType<typeof vi.fn> {
  const mock = vi.fn((input: RequestInfo | URL) => {
    const url = String(input)
    for (const [key, body] of Object.entries(overrides)) {
      if (url.includes(key)) {
        return Promise.resolve(jsonResponse(body, statusFor[key] ?? 200))
      }
    }
    return Promise.resolve(jsonResponse(pageResponse([])))
  })
  vi.stubGlobal('fetch', mock)
  return mock
}

export interface MountOptions {
  props?: Record<string, unknown>
  initialRoute?: string
  stubs?: Record<string, unknown>
}

export async function mountView(component: Component, options: MountOptions = {}) {
  const router = createRouter({ history: createMemoryHistory(), routes })
  await router.push(options.initialRoute ?? '/')
  await router.isReady()
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false, staleTime: 0, gcTime: 0 } },
  })
  return mount(component, {
    props: options.props,
    global: {
      plugins: [createPinia(), [VueQueryPlugin, { queryClient }], PrimeVue, ToastService, router],
      stubs: (options.stubs ?? {}) as never,
    },
  })
}

/** Flush pending microtasks a few times so chained queries settle. */
export async function settle(): Promise<void> {
  for (let i = 0; i < 4; i += 1) {
    await Promise.resolve()
    await new Promise((resolve) => setTimeout(resolve, 0))
  }
}
