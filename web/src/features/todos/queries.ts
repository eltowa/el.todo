import { useMutation, useQuery, useQueryClient } from '@tanstack/vue-query'
import { apiRequest } from '@/shared/api/client'
import type { Paged, Todo, TodoPriority, TodoStatus } from '@/shared/api/types'

export interface TodoFilters {
  scope?: 'all' | 'personal' | 'workspace'
  workspaceId?: string
  state?: 'active' | 'archived' | 'deleted'
  status?: TodoStatus[]
  priority?: TodoPriority[]
  overdue?: boolean
  assignedToMe?: boolean
  categoryId?: string
  tagId?: string[]
  q?: string
  sort?: string
  direction?: 'asc' | 'desc'
  page: number
  pageSize: number
}

export const todoKeys = {
  all: ['todos'] as const,
  list: (filters: TodoFilters) => ['todos', 'list', filters] as const,
  detail: (id: string) => ['todos', 'detail', id] as const,
  assigned: (page: number, pageSize: number) => ['todos', 'assigned', { page, pageSize }] as const,
}

export function useTodosQuery(filters: TodoFilters) {
  return useQuery({
    queryKey: todoKeys.list(filters),
    queryFn: () => apiRequest<Paged<Todo>>('/todos', { query: { ...filters } }),
    placeholderData: (previous) => previous,
  })
}

export function useTodoQuery(id: string) {
  return useQuery({
    queryKey: todoKeys.detail(id),
    queryFn: () => apiRequest<Todo>(`/todos/${id}`),
    enabled: Boolean(id),
  })
}

export interface CreateTodoInput {
  title: string
  description?: string | null
  priority: TodoPriority
  dueAt?: string | null
  workspaceId?: string | null
  categoryId?: string | null
}

export function useCreateTodoMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: CreateTodoInput) =>
      apiRequest<Todo>('/todos', { method: 'POST', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: todoKeys.all }),
  })
}

export function useCompleteTodoMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => apiRequest<Todo>(`/todos/${id}/complete`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: todoKeys.all }),
  })
}

export function useReopenTodoMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => apiRequest<Todo>(`/todos/${id}/reopen`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: todoKeys.all }),
  })
}

export function useDeleteTodoMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => apiRequest<void>(`/todos/${id}`, { method: 'DELETE' }),
    onSuccess: () => client.invalidateQueries({ queryKey: todoKeys.all }),
  })
}

export function useRestoreTodoMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => apiRequest<Todo>(`/todos/${id}/restore`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: todoKeys.all }),
  })
}

export function useArchiveTodoMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => apiRequest<Todo>(`/todos/${id}/archive`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: todoKeys.all }),
  })
}

export function useUnarchiveTodoMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => apiRequest<Todo>(`/todos/${id}/unarchive`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: todoKeys.all }),
  })
}

export function useUpdateTodoMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { id: string; ifMatch: string; patch: Record<string, unknown> }) =>
      apiRequest<Todo>(`/todos/${input.id}`, {
        method: 'PATCH',
        body: input.patch,
        headers: { 'If-Match': input.ifMatch },
      }),
    onSuccess: () => client.invalidateQueries({ queryKey: todoKeys.all }),
  })
}

export function useAssignedTodosQuery(page: number, pageSize: number) {
  return useQuery({
    queryKey: todoKeys.assigned(page, pageSize),
    queryFn: () => apiRequest<Paged<Todo>>('/me/assigned-todos', { query: { page, pageSize } }),
    placeholderData: (previous) => previous,
  })
}
