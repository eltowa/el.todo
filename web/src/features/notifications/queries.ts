import { useMutation, useQuery, useQueryClient } from '@tanstack/vue-query'
import { apiRequest } from '@/shared/api/client'
import type { Notification, NotificationPreference, Paged } from '@/shared/api/types'

export const notificationKeys = {
  all: ['notifications'] as const,
  list: (unreadOnly: boolean, page: number, pageSize: number) =>
    ['notifications', 'list', { unreadOnly, page, pageSize }] as const,
  unreadCount: ['notifications', 'unreadCount'] as const,
  preferences: ['notifications', 'preferences'] as const,
}

export function useNotificationsQuery(unreadOnly: boolean, page: number, pageSize: number) {
  return useQuery({
    queryKey: notificationKeys.list(unreadOnly, page, pageSize),
    queryFn: () =>
      apiRequest<Paged<Notification>>('/notifications', { query: { unreadOnly, page, pageSize } }),
    placeholderData: (previous) => previous,
  })
}

export function useUnreadCountQuery() {
  return useQuery({
    queryKey: notificationKeys.unreadCount,
    queryFn: () => apiRequest<{ count: number }>('/notifications/unread-count'),
    refetchInterval: 30_000,
  })
}

export function useMarkReadMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => apiRequest<void>(`/notifications/${id}/read`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: notificationKeys.all }),
  })
}

export function useMarkAllReadMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: () => apiRequest<void>('/notifications/read-all', { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: notificationKeys.all }),
  })
}

export function useNotificationPreferencesQuery() {
  return useQuery({
    queryKey: notificationKeys.preferences,
    queryFn: () => apiRequest<NotificationPreference[]>('/notifications/preferences'),
  })
}

export function useUpdateNotificationPreferencesMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (preferences: NotificationPreference[]) =>
      apiRequest<void>('/notifications/preferences', {
        method: 'PUT',
        body: {
          preferences: preferences.map((p) => ({
            category: p.category,
            inAppEnabled: p.inAppEnabled,
            emailEnabled: p.emailEnabled,
          })),
        },
      }),
    onSuccess: () => client.invalidateQueries({ queryKey: notificationKeys.preferences }),
  })
}
