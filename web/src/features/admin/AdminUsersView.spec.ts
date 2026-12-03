import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia } from 'pinia'
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query'
import PrimeVue from 'primevue/config'
import ToastService from 'primevue/toastservice'
import AdminUsersView from './AdminUsersView.vue'

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  })
}

function mountView() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return mount(AdminUsersView, {
    global: { plugins: [createPinia(), [VueQueryPlugin, { queryClient }], PrimeVue, ToastService] },
  })
}

describe('AdminUsersView', () => {
  afterEach(() => vi.restoreAllMocks())

  it('renders the empty state when no users match', async () => {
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

    expect(wrapper.text()).toContain('No users found')
  })

  it('renders users returned by the API', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue(
        jsonResponse({
          items: [
            {
              id: '66666666-6666-6666-6666-666666666666',
              email: 'admin@example.com',
              displayName: 'Platform Admin',
              status: 'Active',
              createdAt: '2026-01-01T00:00:00Z',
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

    expect(wrapper.text()).toContain('Platform Admin')
    expect(wrapper.text()).toContain('admin@example.com')
  })
})
