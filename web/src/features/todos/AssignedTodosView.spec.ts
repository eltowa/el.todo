import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia } from 'pinia'
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query'
import { createMemoryHistory, createRouter } from 'vue-router'
import PrimeVue from 'primevue/config'
import ToastService from 'primevue/toastservice'
import AssignedTodosView from './AssignedTodosView.vue'

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  })
}

function mountView() {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', name: 'assigned', component: AssignedTodosView },
      { path: '/t/:id', name: 'todo-detail', component: { template: '<div />' } },
    ],
  })
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return mount(AssignedTodosView, {
    global: {
      plugins: [createPinia(), [VueQueryPlugin, { queryClient }], PrimeVue, ToastService, router],
    },
  })
}

describe('AssignedTodosView', () => {
  afterEach(() => vi.restoreAllMocks())

  it('renders the empty state when nothing is assigned', async () => {
    vi.stubGlobal(
      'fetch',
      vi
        .fn()
        .mockResolvedValue(
          jsonResponse({ items: [], page: 1, pageSize: 25, total: 0, totalPages: 0 }),
        ),
    )

    const wrapper = mountView()
    await flushPromises()
    await flushPromises()

    expect(wrapper.text()).toContain('Nothing assigned')
  })

  it('renders assigned todos returned by the API', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue(
        jsonResponse({
          items: [
            {
              id: '44444444-4444-4444-4444-444444444444',
              title: 'Review the proposal',
              priority: 'High',
              status: 'Pending',
              dueAt: null,
              workspaceId: '11111111-1111-1111-1111-111111111111',
              categoryId: null,
              createdAt: '2026-01-01T00:00:00Z',
              updatedAt: '2026-01-01T00:00:00Z',
            },
          ],
          page: 1,
          pageSize: 25,
          total: 1,
          totalPages: 1,
        }),
      ),
    )

    const wrapper = mountView()
    await flushPromises()
    await flushPromises()

    expect(wrapper.text()).toContain('Review the proposal')
  })
})
