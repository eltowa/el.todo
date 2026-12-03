import { afterEach, describe, expect, it } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { mountView, pageResponse, stubApi } from '@/test/harness'
import TodosView from './TodosView.vue'
import TodoDetailView from './TodoDetailView.vue'

const todoId = '44444444-4444-4444-4444-444444444444'

afterEach(() => {
  if (typeof localStorage !== 'undefined') localStorage.clear()
})

describe('TodosView', () => {
  it('renders the list header and empty state', async () => {
    stubApi()
    const wrapper = await mountView(TodosView)
    await flushPromises()
    await flushPromises()
    expect(wrapper.text()).toContain('My todos')
    expect(wrapper.text()).toContain('No todos yet')
  })

  it('renders todos returned by the API', async () => {
    stubApi({
      '/todos': pageResponse([
        {
          id: todoId,
          title: 'Ship coverage',
          description: null,
          priority: 'High',
          status: 'Pending',
          dueAt: null,
          workspaceId: null,
          categoryId: null,
          createdAt: '2026-12-01T00:00:00Z',
          updatedAt: '2026-12-01T00:00:00Z',
        },
      ]),
    })
    const wrapper = await mountView(TodosView)
    await flushPromises()
    await flushPromises()
    expect(wrapper.text()).toContain('Ship coverage')
  })
})

describe('TodoDetailView', () => {
  function stubDetail() {
    stubApi({
      '/subtasks': [],
      '/comments': { items: [] },
      '/activity': { items: [] },
      '/reminders': [],
      '/recurrence': {},
      '/relations': [],
      '/members': pageResponse([]),
      '/categories': pageResponse([]),
      '/tags': pageResponse([]),
      '/milestones': [],
      '/projects': pageResponse([]),
      '/cycles': [],
      '/todos/': {
        id: todoId,
        title: 'Write the report',
        description: 'Draft it',
        priority: 'High',
        status: 'Pending',
        dueAt: null,
        workspaceId: null,
        categoryId: null,
        projectId: null,
        milestoneId: null,
        cycleId: null,
        estimate: null,
        archivedAt: null,
        createdAt: '2026-12-01T00:00:00Z',
        updatedAt: '2026-12-01T00:00:00Z',
        version: 1,
      },
    })
  }

  it('renders the detail tabs and form', async () => {
    stubDetail()
    const wrapper = await mountView(TodoDetailView, {
      props: { id: todoId },
      initialRoute: `/todos/${todoId}`,
    })
    await flushPromises()
    await flushPromises()
    expect(wrapper.text()).toContain('Write the report')
    expect(wrapper.text()).toContain('Subtasks')
    expect(wrapper.text()).toContain('Comments')
    expect(wrapper.text()).toContain('Planning')
  })

  it('renders the planning tab for a workspace todo', async () => {
    stubApi({
      '/subtasks': [],
      '/comments': { items: [] },
      '/activity': { items: [] },
      '/reminders': [],
      '/recurrence': {},
      '/relations': [
        {
          id: 'rel-1',
          sourceTodoId: todoId,
          targetTodoId: 'other',
          type: 'Blocks',
          direction: 'outgoing',
          createdAt: '2026-12-01T00:00:00Z',
        },
      ],
      '/members': pageResponse([]),
      '/categories': pageResponse([]),
      '/tags': pageResponse([]),
      '/milestones': [],
      '/projects': pageResponse([{ id: 'p1', name: 'Roadmap' }]),
      '/cycles': [],
      '/todos/': {
        id: todoId,
        title: 'Workspace task',
        description: null,
        priority: 'Low',
        status: 'InProgress',
        dueAt: null,
        workspaceId: 'w1',
        categoryId: null,
        projectId: 'p1',
        milestoneId: null,
        cycleId: null,
        estimate: 3,
        archivedAt: null,
        createdAt: '2026-12-01T00:00:00Z',
        updatedAt: '2026-12-01T00:00:00Z',
        version: 2,
      },
    })
    const wrapper = await mountView(TodoDetailView, {
      props: { id: todoId },
      initialRoute: `/todos/${todoId}`,
    })
    await flushPromises()
    await flushPromises()
    expect(wrapper.text()).toContain('Workspace task')
  })
})
