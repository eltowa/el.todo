import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { mountView, stubApi } from '@/test/harness'
import CyclesView from './CyclesView.vue'
import ProjectDetailView from './ProjectDetailView.vue'
import SavedViewsView from './SavedViewsView.vue'

afterEach(() => {
  vi.restoreAllMocks()
})

describe('CyclesView', () => {
  it('renders the cycles page with empty state', async () => {
    stubApi({ '/cycles': [] })
    const wrapper = await mountView(CyclesView, { initialRoute: '/workspaces/w1/cycles' })
    await flushPromises()
    await flushPromises()
    expect(wrapper.text()).toContain('Cycles')
    expect(wrapper.text()).toContain('No cycles yet')
  })

  it('renders cycles returned by the API', async () => {
    stubApi({
      '/cycles': [
        {
          id: 'c1',
          workspaceId: 'w1',
          name: 'Sprint 1',
          startsOn: '2026-12-01',
          endsOn: '2026-12-14',
          todoCount: 4,
          completedCount: 2,
          createdAt: '2026-12-01T00:00:00Z',
          updatedAt: '2026-12-01T00:00:00Z',
          version: 1,
        },
      ],
    })
    const wrapper = await mountView(CyclesView, { initialRoute: '/workspaces/w1/cycles' })
    await flushPromises()
    await flushPromises()
    expect(wrapper.text()).toContain('Sprint 1')
  })
})

describe('ProjectDetailView', () => {
  it('renders the project and its milestones', async () => {
    stubApi({
      '/milestones': [
        {
          id: 'm1',
          projectId: 'p1',
          name: 'Beta',
          description: null,
          targetDate: '2027-02-01',
          status: 'Upcoming',
          createdAt: '2026-12-01T00:00:00Z',
          updatedAt: '2026-12-01T00:00:00Z',
          version: 1,
        },
      ],
      '/projects/p1': {
        id: 'p1',
        workspaceId: 'w1',
        name: 'Roadmap',
        description: 'Next quarter',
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
    })
    const wrapper = await mountView(ProjectDetailView, {
      initialRoute: '/workspaces/w1/projects/p1',
    })
    await flushPromises()
    await flushPromises()
    expect(wrapper.text()).toContain('Roadmap')
    expect(wrapper.text()).toContain('Beta')
  })
})

describe('SavedViewsView', () => {
  it('renders saved views and favorites', async () => {
    stubApi({
      '/saved-views': [
        {
          id: 'v1',
          workspaceId: null,
          name: 'Open tasks',
          filter: {},
          createdAt: '2026-12-01T00:00:00Z',
          updatedAt: '2026-12-01T00:00:00Z',
          version: 1,
        },
      ],
      '/favorites': [
        { id: 'f1', entityType: 'Project', entityId: 'p1', createdAt: '2026-12-01T00:00:00Z' },
      ],
    })
    const wrapper = await mountView(SavedViewsView, { initialRoute: '/saved-views' })
    await flushPromises()
    await flushPromises()
    expect(wrapper.text()).toContain('Open tasks')
    expect(wrapper.text()).toContain('Project')
  })
})
