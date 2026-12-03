import { useMutation, useQuery, useQueryClient } from '@tanstack/vue-query'
import { apiRequest } from '@/shared/api/client'
import { sessionKeys } from '@/shared/auth/queries'
import type { Profile, Session } from '@/shared/api/types'

export const profileKeys = {
  profile: ['profile'] as const,
  sessions: ['profile', 'sessions'] as const,
}

export function useProfileQuery() {
  return useQuery({
    queryKey: profileKeys.profile,
    queryFn: () => apiRequest<Profile>('/me/profile'),
  })
}

export function useUpdateProfileMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: {
      displayName?: string
      avatarUrl?: string | null
      timeZoneId?: string
      locale?: string
    }) => apiRequest<Profile>('/me/profile', { method: 'PATCH', body: input }),
    onSuccess: () => {
      client.invalidateQueries({ queryKey: profileKeys.profile })
      client.invalidateQueries({ queryKey: sessionKeys.currentUser })
    },
  })
}

export function useUpdatePreferencesMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { timeZoneId?: string; locale?: string }) =>
      apiRequest<{ timeZoneId: string; locale: string }>('/me/preferences', {
        method: 'PATCH',
        body: input,
      }),
    onSuccess: () => client.invalidateQueries({ queryKey: profileKeys.profile }),
  })
}

export function useChangePasswordMutation() {
  return useMutation({
    mutationFn: (input: { currentPassword: string; newPassword: string }) =>
      apiRequest<void>('/me/password', { method: 'PUT', body: input }),
  })
}

export function useChangeEmailMutation() {
  return useMutation({
    mutationFn: (input: { newEmail: string; password: string }) =>
      apiRequest<void>('/me/email/change', { method: 'POST', body: input }),
  })
}

export function useConfirmEmailChangeMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { newEmail: string; token: string }) =>
      apiRequest<void>('/me/email/confirm', { method: 'POST', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: profileKeys.profile }),
  })
}

export interface MfaSetup {
  sharedKey: string
  otpauthUri: string
}

export function useSetupMfaMutation() {
  return useMutation({
    mutationFn: (password: string) =>
      apiRequest<MfaSetup>('/me/mfa/setup', { method: 'POST', body: { password } }),
  })
}

export function useEnableMfaMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (code: string) =>
      apiRequest<{ recoveryCodes: string[] }>('/me/mfa/enable', { method: 'POST', body: { code } }),
    onSuccess: () => client.invalidateQueries({ queryKey: profileKeys.profile }),
  })
}

export function useRegenerateRecoveryCodesMutation() {
  return useMutation({
    mutationFn: (password: string) =>
      apiRequest<{ recoveryCodes: string[] }>('/me/mfa/recovery-codes', {
        method: 'POST',
        body: { password },
      }),
  })
}

export function useDisableMfaMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { password: string; code: string }) =>
      apiRequest<void>('/me/mfa', { method: 'DELETE', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: profileKeys.profile }),
  })
}

export function useSessionsQuery() {
  return useQuery({
    queryKey: profileKeys.sessions,
    queryFn: () => apiRequest<{ items: Session[] }>('/me/sessions'),
  })
}

export function useRevokeSessionMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => apiRequest<void>(`/me/sessions/${id}`, { method: 'DELETE' }),
    onSuccess: () => client.invalidateQueries({ queryKey: profileKeys.sessions }),
  })
}

export function useRevokeOtherSessionsMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (password: string) =>
      apiRequest<void>('/me/sessions', { method: 'DELETE', body: { password } }),
    onSuccess: () => client.invalidateQueries({ queryKey: profileKeys.sessions }),
  })
}

export function useDeleteAccountMutation() {
  return useMutation({
    mutationFn: (input: { password: string; confirmation: string }) =>
      apiRequest<{ purgeAt: string }>('/me', { method: 'DELETE', body: input }),
  })
}

export function useCancelAccountDeletionMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: () => apiRequest<void>('/me/deletion/cancel', { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: profileKeys.profile }),
  })
}
