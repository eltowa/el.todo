import { useMutation, useQuery, useQueryClient } from '@tanstack/vue-query'
import { apiRequest } from '@/shared/api/client'
import type { AdminUserRow, Paged } from '@/shared/api/types'

export interface AdminUserDetails {
  id: string
  email: string | null
  displayName: string
  status: string
  emailConfirmed: boolean
  mfaEnabled: boolean
  roles: string[]
  sessionCount: number
  workspaceCount: number
}

export interface AuditEvent {
  id: string
  occurredAt: string
  eventType: string
  actorUserId: string | null
  subjectUserId: string | null
  correlationId: string | null
  data: string
}

export interface EmailDeliveryRow {
  id: string
  toAddress: string
  templateKey: string
  status: string
  attemptCount: number
  nextAttemptAt: string
  lastError: string | null
  createdAt: string
  sentAt: string | null
  completedAt: string | null
}

export const adminKeys = {
  users: (q: string, status: string, page: number, pageSize: number) =>
    ['admin', 'users', { q, status, page, pageSize }] as const,
  user: (id: string) => ['admin', 'user', id] as const,
  audit: (type: string, page: number, pageSize: number) =>
    ['admin', 'audit', { type, page, pageSize }] as const,
  email: (status: string, templateKey: string) =>
    ['admin', 'email', { status, templateKey }] as const,
}

export function useAdminUsersQuery(q: string, status: string, page: number, pageSize: number) {
  return useQuery({
    queryKey: adminKeys.users(q, status, page, pageSize),
    queryFn: () =>
      apiRequest<Paged<AdminUserRow>>('/admin/users', { query: { q, status, page, pageSize } }),
    placeholderData: (previous) => previous,
  })
}

export function useAdminUserQuery(id: string) {
  return useQuery({
    queryKey: adminKeys.user(id),
    queryFn: () => apiRequest<AdminUserDetails>(`/admin/users/${id}`),
    enabled: Boolean(id),
  })
}

export function useDisableUserMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { id: string; reason: string }) =>
      apiRequest<void>(`/admin/users/${input.id}/disable`, {
        method: 'POST',
        body: { reason: input.reason },
      }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['admin'] }),
  })
}

export function useReactivateUserMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) =>
      apiRequest<void>(`/admin/users/${id}/reactivate`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['admin'] }),
  })
}

export function useAssignRolesMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { id: string; roles: string[] }) =>
      apiRequest<void>(`/admin/users/${input.id}/roles`, {
        method: 'PUT',
        body: { roles: input.roles },
      }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['admin'] }),
  })
}

export function useAuditEventsQuery(type: string, page: number, pageSize: number) {
  return useQuery({
    queryKey: adminKeys.audit(type, page, pageSize),
    queryFn: () =>
      apiRequest<Paged<AuditEvent>>('/admin/audit-events', { query: { type, page, pageSize } }),
    placeholderData: (previous) => previous,
  })
}

export function useEmailDeliveriesQuery(status: string, templateKey: string) {
  return useQuery({
    queryKey: adminKeys.email(status, templateKey),
    queryFn: () =>
      apiRequest<Paged<EmailDeliveryRow>>('/admin/email-deliveries', {
        query: { status, templateKey, pageSize: 100 },
      }),
  })
}
