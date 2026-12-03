import { useMutation, useQuery, useQueryClient } from '@tanstack/vue-query'
import { apiRequest } from '@/shared/api/client'
import { todoKeys } from './queries'
import type { ActivityEntry, Comment, Recurrence, Reminder, Subtask } from '@/shared/api/types'

export const detailKeys = {
  subtasks: (todoId: string) => ['todos', todoId, 'subtasks'] as const,
  comments: (todoId: string) => ['todos', todoId, 'comments'] as const,
  activity: (todoId: string) => ['todos', todoId, 'activity'] as const,
  assignees: (todoId: string) => ['todos', todoId, 'assignees'] as const,
  recurrence: (todoId: string) => ['todos', todoId, 'recurrence'] as const,
  reminders: (todoId: string) => ['todos', todoId, 'reminders'] as const,
}

// --- Subtasks ---
export function useSubtasksQuery(todoId: string) {
  return useQuery({
    queryKey: detailKeys.subtasks(todoId),
    queryFn: () => apiRequest<Subtask[]>(`/todos/${todoId}/subtasks`),
    enabled: Boolean(todoId),
  })
}

export function useCreateSubtaskMutation(todoId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (title: string) =>
      apiRequest<Subtask>(`/todos/${todoId}/subtasks`, { method: 'POST', body: { title } }),
    onSuccess: () => client.invalidateQueries({ queryKey: detailKeys.subtasks(todoId) }),
  })
}

export function useUpdateSubtaskMutation(todoId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { id: string; title?: string; isCompleted?: boolean }) =>
      apiRequest<Subtask>(`/todos/${todoId}/subtasks/${input.id}`, {
        method: 'PATCH',
        body: { title: input.title, isCompleted: input.isCompleted },
      }),
    onSuccess: () => client.invalidateQueries({ queryKey: detailKeys.subtasks(todoId) }),
  })
}

export function useDeleteSubtaskMutation(todoId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) =>
      apiRequest<void>(`/todos/${todoId}/subtasks/${id}`, { method: 'DELETE' }),
    onSuccess: () => client.invalidateQueries({ queryKey: detailKeys.subtasks(todoId) }),
  })
}

export function useReorderSubtasksMutation(todoId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (ids: string[]) =>
      apiRequest<void>(`/todos/${todoId}/subtasks/order`, { method: 'PUT', body: { ids } }),
    onSuccess: () => client.invalidateQueries({ queryKey: detailKeys.subtasks(todoId) }),
  })
}

// --- Comments ---
export function useCommentsQuery(todoId: string) {
  return useQuery({
    queryKey: detailKeys.comments(todoId),
    queryFn: () =>
      apiRequest<{ items: Comment[] }>(`/todos/${todoId}/comments`, { query: { pageSize: 100 } }),
    enabled: Boolean(todoId),
  })
}

export function useAddCommentMutation(todoId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { body: string; mentionedUserIds: string[] }) =>
      apiRequest<Comment>(`/todos/${todoId}/comments`, { method: 'POST', body: input }),
    onSuccess: () => {
      client.invalidateQueries({ queryKey: detailKeys.comments(todoId) })
      client.invalidateQueries({ queryKey: detailKeys.activity(todoId) })
    },
  })
}

export function useDeleteCommentMutation(todoId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) =>
      apiRequest<void>(`/todos/${todoId}/comments/${id}`, { method: 'DELETE' }),
    onSuccess: () => client.invalidateQueries({ queryKey: detailKeys.comments(todoId) }),
  })
}

// --- Activity ---
export function useActivityQuery(todoId: string) {
  return useQuery({
    queryKey: detailKeys.activity(todoId),
    queryFn: () =>
      apiRequest<{ items: ActivityEntry[] }>(`/todos/${todoId}/activity`, {
        query: { pageSize: 100 },
      }),
    enabled: Boolean(todoId),
  })
}

// --- Watch ---
export function useWatchTodoMutation(todoId: string) {
  return useMutation({
    mutationFn: (watching: boolean) =>
      watching
        ? apiRequest<void>(`/todos/${todoId}/watch`, { method: 'PUT' })
        : apiRequest<void>(`/todos/${todoId}/watch`, { method: 'DELETE' }),
  })
}

// --- Assignees ---
export function useAssignTodoMutation(todoId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (userId: string) =>
      apiRequest<unknown>(`/todos/${todoId}/assignees`, { method: 'POST', body: { userId } }),
    onSuccess: () => {
      client.invalidateQueries({ queryKey: detailKeys.activity(todoId) })
      client.invalidateQueries({ queryKey: todoKeys.detail(todoId) })
    },
  })
}

export function useUnassignTodoMutation(todoId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (userId: string) =>
      apiRequest<void>(`/todos/${todoId}/assignees/${userId}`, { method: 'DELETE' }),
    onSuccess: () => client.invalidateQueries({ queryKey: detailKeys.activity(todoId) }),
  })
}

// --- Recurrence ---
export function useRecurrenceQuery(todoId: string) {
  return useQuery({
    queryKey: detailKeys.recurrence(todoId),
    queryFn: () => apiRequest<Recurrence>(`/todos/${todoId}/recurrence`),
    enabled: Boolean(todoId),
    retry: false,
  })
}

export interface RecurrenceInput {
  frequency: 'Daily' | 'Weekly' | 'Monthly' | 'Yearly'
  interval: number
  byWeekdays: number[] | null
  byMonthDay: number | null
  startLocal: string
  timeZoneId: string
  endsOn: string | null
  maxOccurrences: number | null
  generationPolicy: 'OnSchedule' | 'AfterCompletion'
}

export function useCreateRecurrenceMutation(todoId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: RecurrenceInput) =>
      apiRequest<Recurrence>(`/todos/${todoId}/recurrence`, { method: 'POST', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: detailKeys.recurrence(todoId) }),
  })
}

export function useStopRecurrenceMutation(todoId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (mode: 'Pause' | 'End') =>
      apiRequest<void>(`/todos/${todoId}/recurrence/stop`, { method: 'POST', body: { mode } }),
    onSuccess: () => client.invalidateQueries({ queryKey: detailKeys.recurrence(todoId) }),
  })
}

// --- Reminders ---
export function useRemindersQuery(todoId: string) {
  return useQuery({
    queryKey: detailKeys.reminders(todoId),
    queryFn: () => apiRequest<Reminder[]>(`/todos/${todoId}/reminders`),
    enabled: Boolean(todoId),
  })
}

export interface ReminderInput {
  kind: 'Absolute' | 'BeforeDue'
  remindAt: string | null
  offsetMinutes: number | null
  recipientUserId: string | null
}

export function useCreateReminderMutation(todoId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: ReminderInput) =>
      apiRequest<Reminder>(`/todos/${todoId}/reminders`, { method: 'POST', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: detailKeys.reminders(todoId) }),
  })
}

export function useDeleteReminderMutation(todoId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) =>
      apiRequest<void>(`/todos/${todoId}/reminders/${id}`, { method: 'DELETE' }),
    onSuccess: () => client.invalidateQueries({ queryKey: detailKeys.reminders(todoId) }),
  })
}

// --- Tags ---
export function useAssignTagMutation(todoId: string) {
  return useMutation({
    mutationFn: (tagId: string) =>
      apiRequest<void>(`/todos/${todoId}/tags/${tagId}`, { method: 'PUT' }),
  })
}

export function useRemoveTagMutation(todoId: string) {
  return useMutation({
    mutationFn: (tagId: string) =>
      apiRequest<void>(`/todos/${todoId}/tags/${tagId}`, { method: 'DELETE' }),
  })
}
