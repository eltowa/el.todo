import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { mountView, pageResponse, stubApi } from '@/test/harness'
import AdminAuditView from './AdminAuditView.vue'

afterEach(() => {
  vi.restoreAllMocks()
})

describe('AdminAuditView', () => {
  it('renders the audit and email tabs', async () => {
    stubApi({
      '/admin/audit-events': pageResponse([
        {
          id: 'e1',
          occurredAt: '2026-12-01T00:00:00Z',
          eventType: 'LoginSucceeded',
          actorUserId: 'u1',
          subjectUserId: null,
          correlationId: 'c1',
        },
      ]),
      '/admin/email-deliveries': pageResponse([
        {
          id: 'd1',
          toAddress: 'a@example.com',
          templateKey: 'WorkspaceInvitation',
          status: 'Sent',
          attemptCount: 1,
          lastError: null,
          createdAt: '2026-12-01T00:00:00Z',
        },
      ]),
    })
    const wrapper = await mountView(AdminAuditView, { initialRoute: '/admin/audit' })
    await flushPromises()
    await flushPromises()
    expect(wrapper.text()).toContain('Audit & email')
    expect(wrapper.text()).toContain('LoginSucceeded')
  })
})
