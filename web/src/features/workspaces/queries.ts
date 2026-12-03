import { computed, toValue, type MaybeRefOrGetter } from 'vue'
import { useMutation, useQuery, useQueryClient } from '@tanstack/vue-query'
import { apiRequest } from '@/shared/api/client'
import type {
  Invitation,
  Paged,
  Workspace,
  WorkspaceAccess,
  WorkspaceMember,
  WorkspaceRole,
} from '@/shared/api/types'

export const workspaceKeys = {
  all: ['workspaces'] as const,
  list: (page: number, pageSize: number) => ['workspaces', 'list', { page, pageSize }] as const,
  detail: (id: string) => ['workspaces', 'detail', id] as const,
  access: (id: string) => ['workspaces', 'access', id] as const,
  members: (id: string, page: number, pageSize: number) =>
    ['workspaces', 'members', id, { page, pageSize }] as const,
  invitations: (id: string) => ['workspaces', 'invitations', id] as const,
  myInvitations: ['workspaces', 'myInvitations'] as const,
  audit: (id: string) => ['workspaces', 'audit', id] as const,
}

export function useWorkspacesQuery(page: number, pageSize: number) {
  return useQuery({
    queryKey: workspaceKeys.list(page, pageSize),
    queryFn: () => apiRequest<Paged<Workspace>>('/workspaces', { query: { page, pageSize } }),
    placeholderData: (previous) => previous,
  })
}

export function useWorkspaceQuery(id: string) {
  return useQuery({
    queryKey: workspaceKeys.detail(id),
    queryFn: () => apiRequest<Workspace>(`/workspaces/${id}`),
    enabled: Boolean(id),
  })
}

export function useWorkspaceAccessQuery(id: string) {
  return useQuery({
    queryKey: workspaceKeys.access(id),
    queryFn: () => apiRequest<WorkspaceAccess>(`/workspaces/${id}/me`),
    enabled: Boolean(id),
  })
}

export function useCreateWorkspaceMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { name: string; description?: string | null }) =>
      apiRequest<Workspace>('/workspaces', { method: 'POST', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: workspaceKeys.all }),
  })
}

export function useUpdateWorkspaceMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: {
      id: string
      ifMatch: string
      patch: { name?: string; description?: string | null }
    }) =>
      apiRequest<Workspace>(`/workspaces/${input.id}`, {
        method: 'PATCH',
        body: input.patch,
        headers: { 'If-Match': input.ifMatch },
      }),
    onSuccess: (_data, variables) => {
      client.invalidateQueries({ queryKey: workspaceKeys.detail(variables.id) })
      client.invalidateQueries({ queryKey: workspaceKeys.all })
    },
  })
}

export function useArchiveWorkspaceMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) =>
      apiRequest<Workspace>(`/workspaces/${id}/archive`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: workspaceKeys.all }),
  })
}

export function useDeleteWorkspaceMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { id: string; confirmName: string }) =>
      apiRequest<void>(`/workspaces/${input.id}`, {
        method: 'DELETE',
        body: { confirmName: input.confirmName },
      }),
    onSuccess: () => client.invalidateQueries({ queryKey: workspaceKeys.all }),
  })
}

export function useTransferOwnershipMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { id: string; targetUserId: string }) =>
      apiRequest<Workspace>(`/workspaces/${input.id}/transfer-ownership`, {
        method: 'POST',
        body: { targetUserId: input.targetUserId },
      }),
    onSuccess: (_data, variables) => {
      client.invalidateQueries({ queryKey: workspaceKeys.detail(variables.id) })
      client.invalidateQueries({ queryKey: workspaceKeys.members(variables.id, 1, 100) })
    },
  })
}

export function useWorkspaceMembersQuery(
  id: MaybeRefOrGetter<string>,
  page: number,
  pageSize: number,
) {
  return useQuery({
    queryKey: computed(() => workspaceKeys.members(toValue(id), page, pageSize)),
    queryFn: () =>
      apiRequest<Paged<WorkspaceMember>>(`/workspaces/${toValue(id)}/members`, {
        query: { page, pageSize },
      }),
    enabled: computed(() => Boolean(toValue(id))),
    placeholderData: (previous) => previous,
  })
}

export function useChangeMemberRoleMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { id: string; userId: string; role: WorkspaceRole }) =>
      apiRequest<unknown>(`/workspaces/${input.id}/members/${input.userId}`, {
        method: 'PATCH',
        body: { role: input.role },
      }),
    onSuccess: (_data, variables) =>
      client.invalidateQueries({ queryKey: ['workspaces', 'members', variables.id] }),
  })
}

export function useRemoveMemberMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { id: string; userId: string }) =>
      apiRequest<void>(`/workspaces/${input.id}/members/${input.userId}`, { method: 'DELETE' }),
    onSuccess: (_data, variables) =>
      client.invalidateQueries({ queryKey: ['workspaces', 'members', variables.id] }),
  })
}

export function useLeaveWorkspaceMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => apiRequest<void>(`/workspaces/${id}/leave`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: workspaceKeys.all }),
  })
}

export function useWorkspaceInvitationsQuery(id: string) {
  return useQuery({
    queryKey: workspaceKeys.invitations(id),
    queryFn: () =>
      apiRequest<Paged<Invitation>>(`/workspaces/${id}/invitations`, { query: { pageSize: 100 } }),
    enabled: Boolean(id),
  })
}

export function useInviteMemberMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { id: string; email: string; role: WorkspaceRole }) =>
      apiRequest<Invitation>(`/workspaces/${input.id}/invitations`, {
        method: 'POST',
        body: { email: input.email, role: input.role },
      }),
    onSuccess: (_data, variables) =>
      client.invalidateQueries({ queryKey: workspaceKeys.invitations(variables.id) }),
  })
}

export function useCancelInvitationMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { id: string; invitationId: string }) =>
      apiRequest<void>(`/workspaces/${input.id}/invitations/${input.invitationId}`, {
        method: 'DELETE',
      }),
    onSuccess: (_data, variables) =>
      client.invalidateQueries({ queryKey: workspaceKeys.invitations(variables.id) }),
  })
}

export function useResendInvitationMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { id: string; invitationId: string }) =>
      apiRequest<void>(`/workspaces/${input.id}/invitations/${input.invitationId}/resend`, {
        method: 'POST',
      }),
    onSuccess: (_data, variables) =>
      client.invalidateQueries({ queryKey: workspaceKeys.invitations(variables.id) }),
  })
}

export function useMyInvitationsQuery() {
  return useQuery({
    queryKey: workspaceKeys.myInvitations,
    queryFn: () => apiRequest<Invitation[]>('/me/invitations'),
  })
}

export function useAcceptInvitationMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (token: string) =>
      apiRequest<{ workspaceId: string }>('/invitations/accept', {
        method: 'POST',
        body: { token },
      }),
    onSuccess: () => {
      client.invalidateQueries({ queryKey: workspaceKeys.all })
      client.invalidateQueries({ queryKey: workspaceKeys.myInvitations })
    },
  })
}

export function useRejectInvitationMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (token: string) =>
      apiRequest<void>('/invitations/reject', { method: 'POST', body: { token } }),
    onSuccess: () => client.invalidateQueries({ queryKey: workspaceKeys.myInvitations }),
  })
}

export interface InvitationPreview {
  workspaceName: string | null
  role: string
  emailMasked: string
}

export function usePreviewInvitationMutation() {
  return useMutation({
    mutationFn: (token: string) =>
      apiRequest<InvitationPreview>('/invitations/preview', { method: 'POST', body: { token } }),
  })
}

export function useWorkspaceAuditQuery(id: string) {
  return useQuery({
    queryKey: workspaceKeys.audit(id),
    queryFn: () =>
      apiRequest<
        Paged<{
          id: string
          occurredAt: string
          eventType: string
          actorUserId: string | null
          data: string
        }>
      >(`/workspaces/${id}/audit-events`, { query: { pageSize: 50 } }),
    enabled: Boolean(id),
  })
}
