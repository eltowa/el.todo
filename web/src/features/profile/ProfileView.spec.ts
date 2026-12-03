import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia } from 'pinia'
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query'
import PrimeVue from 'primevue/config'
import ToastService from 'primevue/toastservice'
import ProfileView from './ProfileView.vue'

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  })
}

function mountView() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return mount(ProfileView, {
    global: { plugins: [createPinia(), [VueQueryPlugin, { queryClient }], PrimeVue, ToastService] },
  })
}

describe('ProfileView', () => {
  afterEach(() => vi.restoreAllMocks())

  it('renders the profile and the security sections', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn((input: RequestInfo | URL) => {
        const url = String(input)
        if (url.includes('/me/sessions')) return Promise.resolve(jsonResponse({ items: [] }))
        if (url.includes('/me/profile')) {
          return Promise.resolve(
            jsonResponse({
              id: '33333333-3333-3333-3333-333333333333',
              email: 'person@example.com',
              displayName: 'An Nguyen',
              avatarUrl: null,
              emailConfirmed: true,
              timeZoneId: 'Europe/London',
              locale: 'en',
              mfaEnabled: false,
              hasPassword: true,
              status: 'Active',
            }),
          )
        }
        return Promise.resolve(jsonResponse({}, 404))
      }),
    )

    const wrapper = mountView()
    await flushPromises()
    await flushPromises()

    expect(wrapper.text()).toContain('Profile & security')
    expect(wrapper.text()).toContain('person@example.com')
    expect(wrapper.text()).toContain('Change password')
    expect(wrapper.text()).toContain('Two-factor authentication')
    expect(wrapper.text()).toContain('Sessions')
    expect(wrapper.text()).toContain('Danger zone')
  })
})
