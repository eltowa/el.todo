import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia } from 'pinia'
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query'
import PrimeVue from 'primevue/config'
import ToastService from 'primevue/toastservice'
import OrganizationView from './OrganizationView.vue'

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  })
}

function emptyPage() {
  return { items: [], page: 1, pageSize: 100, total: 0, totalPages: 0 }
}

function mountView() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return mount(OrganizationView, {
    global: { plugins: [createPinia(), [VueQueryPlugin, { queryClient }], PrimeVue, ToastService] },
  })
}

describe('OrganizationView', () => {
  afterEach(() => vi.restoreAllMocks())

  it('renders categories and tags panels with empty states', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn((input: RequestInfo | URL) => {
        const url = String(input)
        if (url.includes('/categories') || url.includes('/tags') || url.includes('/workspaces')) {
          return Promise.resolve(jsonResponse(emptyPage()))
        }
        return Promise.resolve(jsonResponse({}, 404))
      }),
    )

    const wrapper = mountView()
    await flushPromises()
    await flushPromises()

    expect(wrapper.text()).toContain('Categories')
    expect(wrapper.text()).toContain('Tags')
    expect(wrapper.text()).toContain('No categories yet')
    expect(wrapper.text()).toContain('No tags yet')
  })

  it('lists categories returned by the API', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn((input: RequestInfo | URL) => {
        const url = String(input)
        if (url.includes('/categories')) {
          return Promise.resolve(
            jsonResponse({
              items: [
                {
                  id: '22222222-2222-2222-2222-222222222222',
                  name: 'Deep Work',
                  scope: 'Personal',
                  workspaceId: null,
                  color: '#3366ff',
                  createdAt: '2026-01-01T00:00:00Z',
                  updatedAt: '2026-01-01T00:00:00Z',
                  version: 1,
                },
              ],
              page: 1,
              pageSize: 100,
              total: 1,
              totalPages: 1,
            }),
          )
        }
        return Promise.resolve(jsonResponse(emptyPage()))
      }),
    )

    const wrapper = mountView()
    await flushPromises()
    await flushPromises()

    expect(wrapper.text()).toContain('Deep Work')
  })
})
