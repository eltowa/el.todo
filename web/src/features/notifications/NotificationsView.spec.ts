import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia } from 'pinia'
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query'
import { createMemoryHistory, createRouter } from 'vue-router'
import PrimeVue from 'primevue/config'
import ToastService from 'primevue/toastservice'
import NotificationsView from './NotificationsView.vue'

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
      { path: '/', name: 'notifications', component: NotificationsView },
      { path: '/todos/:id', name: 'todo-detail', component: { template: '<div />' } },
    ],
  })
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return mount(NotificationsView, {
    global: {
      plugins: [createPinia(), [VueQueryPlugin, { queryClient }], PrimeVue, ToastService, router],
    },
  })
}

describe('NotificationsView', () => {
  afterEach(() => vi.restoreAllMocks())

  it('renders the empty inbox state', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn((input: RequestInfo | URL) => {
        const url = String(input)
        if (url.includes('/unread-count')) return Promise.resolve(jsonResponse({ count: 0 }))
        if (url.includes('/preferences')) return Promise.resolve(jsonResponse([]))
        return Promise.resolve(
          jsonResponse({ items: [], page: 1, pageSize: 25, total: 0, totalPages: 0 }),
        )
      }),
    )

    const wrapper = mountView()
    await flushPromises()
    await flushPromises()

    expect(wrapper.text()).toContain('No notifications')
  })

  it('renders notifications returned by the API', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn((input: RequestInfo | URL) => {
        const url = String(input)
        if (url.includes('/unread-count')) return Promise.resolve(jsonResponse({ count: 1 }))
        if (url.includes('/preferences')) return Promise.resolve(jsonResponse([]))
        return Promise.resolve(
          jsonResponse({
            items: [
              {
                id: '55555555-5555-5555-5555-555555555555',
                category: 'TaskAssigned',
                title: 'Assigned: Write docs',
                body: 'Write docs was assigned to you',
                linkPath: '/todos/1',
                isRead: false,
                readAt: null,
                createdAt: '2026-01-01T00:00:00Z',
              },
            ],
            page: 1,
            pageSize: 25,
            total: 1,
            totalPages: 1,
          }),
        )
      }),
    )

    const wrapper = mountView()
    await flushPromises()
    await flushPromises()

    expect(wrapper.text()).toContain('Assigned: Write docs')
    expect(wrapper.text()).toContain('1 unread')
  })
})
