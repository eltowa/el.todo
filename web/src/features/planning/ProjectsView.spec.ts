import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia } from 'pinia'
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query'
import PrimeVue from 'primevue/config'
import ToastService from 'primevue/toastservice'

vi.mock('vue-router', () => ({
  useRoute: () => ({ params: { workspaceId: '11111111-1111-1111-1111-111111111111' } }),
  useRouter: () => ({ push: vi.fn() }),
}))

import ProjectsView from './ProjectsView.vue'

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  })
}

function mountView() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return mount(ProjectsView, {
    global: { plugins: [createPinia(), [VueQueryPlugin, { queryClient }], PrimeVue, ToastService] },
  })
}

describe('ProjectsView', () => {
  afterEach(() => vi.restoreAllMocks())

  it('renders the empty state when there are no projects', async () => {
    vi.stubGlobal(
      'fetch',
      vi
        .fn()
        .mockResolvedValue(
          jsonResponse({ items: [], page: 1, pageSize: 50, total: 0, totalPages: 0 }),
        ),
    )

    const wrapper = mountView()
    await flushPromises()
    await flushPromises()

    expect(wrapper.text()).toContain('No projects yet')
  })

  it('renders projects returned by the API', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue(
        jsonResponse({
          items: [
            {
              id: '22222222-2222-2222-2222-222222222222',
              workspaceId: '11111111-1111-1111-1111-111111111111',
              name: 'Roadmap',
              description: null,
              status: 'Started',
              leadUserId: null,
              targetDate: '2027-03-31',
              color: '#4F46E5',
              todoCount: 4,
              completedCount: 1,
              createdAt: '2026-12-01T00:00:00Z',
              updatedAt: '2026-12-01T00:00:00Z',
              version: 1,
            },
          ],
          page: 1,
          pageSize: 50,
          total: 1,
          totalPages: 1,
        }),
      ),
    )

    const wrapper = mountView()
    await flushPromises()
    await flushPromises()

    expect(wrapper.text()).toContain('Roadmap')
    expect(wrapper.text()).toContain('1/4')
  })
})
