import { useMutation, useQuery, useQueryClient } from '@tanstack/vue-query'
import { apiRequest } from '@/shared/api/client'
import { clearAuthTokens, storeAuthTokens } from '@/shared/auth/token'
import type { CurrentUser } from '@/shared/api/types'

export const sessionKeys = {
  currentUser: ['session', 'currentUser'] as const,
}

export function useCurrentUserQuery() {
  return useQuery({
    queryKey: sessionKeys.currentUser,
    queryFn: () => apiRequest<CurrentUser>('/me'),
    retry: false,
    staleTime: 60_000,
  })
}

export interface LoginInput {
  email: string
  password: string
  persistent: boolean
}

export interface LoginResult {
  status: 'Authenticated' | 'MfaRequired'
  accessToken?: string
  refreshToken?: string
  expiresAt?: string
}

function rememberTokens(result: LoginResult): LoginResult {
  if (result.accessToken && result.refreshToken) {
    storeAuthTokens({
      accessToken: result.accessToken,
      refreshToken: result.refreshToken,
      expiresAt: result.expiresAt,
    })
  }
  return result
}

export function useLoginMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: async (input: LoginInput) =>
      rememberTokens(
        await apiRequest<LoginResult>('/auth/login', { method: 'POST', body: input }),
      ),
    onSuccess: () => client.invalidateQueries({ queryKey: sessionKeys.currentUser }),
  })
}

export interface RegisterInput {
  email: string
  password: string
  displayName: string
  invitationToken?: string
}

export function useRegisterMutation() {
  return useMutation({
    mutationFn: (input: RegisterInput) =>
      apiRequest<{ userId: string }>('/auth/register', { method: 'POST', body: input }),
  })
}

export function useLogoutMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: () => apiRequest<void>('/auth/logout', { method: 'POST' }),
    onSettled: () => {
      clearAuthTokens()
      client.clear()
      client.invalidateQueries({ queryKey: sessionKeys.currentUser })
    },
  })
}

export function useConfirmEmailMutation() {
  return useMutation({
    mutationFn: (input: { userId: string; token: string }) =>
      apiRequest<void>('/auth/confirm-email', { method: 'POST', body: input }),
  })
}

export function useResendConfirmationMutation() {
  return useMutation({
    mutationFn: (email: string) =>
      apiRequest<void>('/auth/resend-confirmation', { method: 'POST', body: { email } }),
  })
}

export function useForgotPasswordMutation() {
  return useMutation({
    mutationFn: (email: string) =>
      apiRequest<void>('/auth/forgot-password', { method: 'POST', body: { email } }),
  })
}

export function useResetPasswordMutation() {
  return useMutation({
    mutationFn: (input: { email: string; token: string; newPassword: string }) =>
      apiRequest<void>('/auth/reset-password', { method: 'POST', body: input }),
  })
}

export function useVerifyMfaMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: async (input: { code: string; rememberBrowser: boolean }) =>
      rememberTokens(
        await apiRequest<LoginResult>('/auth/login/mfa', { method: 'POST', body: input }),
      ),
    onSuccess: () => client.invalidateQueries({ queryKey: sessionKeys.currentUser }),
  })
}

export function useRecoveryCodeMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: async (code: string) =>
      rememberTokens(
        await apiRequest<LoginResult>('/auth/login/recovery-code', {
          method: 'POST',
          body: { code },
        }),
      ),
    onSuccess: () => client.invalidateQueries({ queryKey: sessionKeys.currentUser }),
  })
}
