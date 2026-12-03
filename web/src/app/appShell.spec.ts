import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { mountView, pageResponse, stubApi } from '@/test/harness'
import AppShell from './AppShell.vue'

afterEach(() => {
  vi.restoreAllMocks()
})

describe('AppShell', () => {
  it('renders the navigation and the routed view', async () => {
    stubApi({
      '/notifications/unread-count': { count: 3 },
      '/admin/users': pageResponse([]),
    })
    const wrapper = await mountView(AppShell, { initialRoute: '/' })
    await flushPromises()
    await flushPromises()
    expect(wrapper.text()).toContain('el.todo')
    expect(wrapper.text()).toContain('Dashboard')
    expect(wrapper.text()).toContain('Administration')
  })
})
