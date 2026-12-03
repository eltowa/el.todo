import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { mountView, pageResponse, stubApi } from '@/test/harness'
import WorkspaceView from './WorkspaceView.vue'
import InvitationsView from './InvitationsView.vue'
import WorkspaceRolesView from './WorkspaceRolesView.vue'

afterEach(() => {
  vi.restoreAllMocks()
  if (typeof localStorage !== 'undefined') localStorage.clear()
})

const workspaceId = 'w1'

describe('WorkspaceView', () => {
  it('renders the workspace overview and tabs', async () => {
    stubApi({
      '/workspaces/w1/me': {
        role: 'Owner',
        customRoleId: null,
        permissions: ['MembersManage', 'TodoView'],
        grants: [],
      },
      '/workspaces/w1/members': pageResponse([
        {
          userId: 'u1',
          displayName: 'An Nguyen',
          avatarUrl: null,
          role: 'Member',
          status: 'Active',
          joinedAt: '2026-12-01T00:00:00Z',
          email: 'an@example.com',
        },
      ]),
      '/workspaces/w1/invitations': pageResponse([]),
      '/workspaces/w1/audit-events': pageResponse([]),
      '/workspaces/w1/roles': { builtIn: [], custom: [] },
      '/workspaces/w1/dashboard': {
        totals: { total: 0, completed: 0, pending: 0, overdue: 0 },
        activeMemberCount: 0,
        points: [],
      },
      '/workspaces/w1/reports/member-summary': { workspaceId: 'w1', members: [] },
      '/workspaces/w1': {
        id: workspaceId,
        name: 'Product Team',
        description: 'Shared work',
        status: 'Active',
        myRole: 'Owner',
        memberCount: 1,
        createdAt: '2026-12-01T00:00:00Z',
        updatedAt: '2026-12-01T00:00:00Z',
        version: 1,
      },
    })
    const wrapper = await mountView(WorkspaceView, { props: { workspaceId } })
    await flushPromises()
    await flushPromises()
    expect(wrapper.text()).toContain('Product Team')
    expect(wrapper.text()).toContain('Members')
  })
})

describe('InvitationsView', () => {
  it('renders the invitations page', async () => {
    stubApi({ '/me/invitations': [] })
    const wrapper = await mountView(InvitationsView)
    await flushPromises()
    await flushPromises()
    expect(wrapper.text()).toContain('Invitations')
  })
})

describe('WorkspaceRolesView', () => {
  it('renders built-in and custom roles', async () => {
    stubApi({
      '/roles': {
        builtIn: [{ role: 'Owner', permissions: ['TodoView', 'MembersManage'] }],
        custom: [
          {
            id: 'r1',
            name: 'Curator',
            description: 'Curates',
            permissions: ['OrganizationManage'],
            isSystem: false,
            version: 1,
          },
        ],
      },
    })
    const wrapper = await mountView(WorkspaceRolesView, {
      initialRoute: `/workspaces/${workspaceId}/roles`,
    })
    await flushPromises()
    await flushPromises()
    expect(wrapper.text()).toContain('Roles & permissions')
    expect(wrapper.text()).toContain('Curator')
  })
})
