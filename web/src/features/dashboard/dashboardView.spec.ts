import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { mountView, stubApi } from '@/test/harness'
import DashboardView from './DashboardView.vue'

afterEach(() => {
  vi.restoreAllMocks()
})

describe('DashboardView', () => {
  it('renders the dashboard with empty statistics', async () => {
    stubApi({
      '/dashboard': {
        totals: { total: 0, completed: 0, pending: 0, overdue: 0 },
        activeMemberCount: 0,
        points: [],
      },
      '/dashboard/trends': { from: '2026-11-01', to: '2026-12-01', bucket: 'day', points: [] },
    })
    const wrapper = await mountView(DashboardView, { initialRoute: '/dashboard' })
    await flushPromises()
    await flushPromises()
    expect(wrapper.text()).toContain('Welcome')
  })

  it('renders statistics returned by the API', async () => {
    stubApi({
      '/dashboard/trends': {
        from: '2026-11-01',
        to: '2026-12-01',
        bucket: 'day',
        points: [{ date: '2026-12-01', completed: 2, created: 1 }],
      },
      '/dashboard': {
        totals: { total: 10, completed: 4, pending: 5, overdue: 1 },
        activeMemberCount: 3,
        points: [],
      },
    })
    const wrapper = await mountView(DashboardView, { initialRoute: '/dashboard' })
    await flushPromises()
    await flushPromises()
    expect(wrapper.text()).toContain('10')
  })
})
