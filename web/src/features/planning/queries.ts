import { computed, toValue, type MaybeRefOrGetter } from 'vue'
import { useMutation, useQuery, useQueryClient } from '@tanstack/vue-query'
import { apiRequest } from '@/shared/api/client'
import type {
  Cycle,
  Favorite,
  FavoriteEntityType,
  MemberPermissions,
  Milestone,
  MilestoneStatus,
  Paged,
  Project,
  ProjectStatus,
  SavedView,
  TodoPlanning,
  TodoRelation,
  TodoRelationType,
  WorkspaceCustomRole,
  WorkspaceRole,
  WorkspaceRoles,
} from '@/shared/api/types'

export const planningKeys = {
  projects: (workspaceId: string, status: string) =>
    ['planning', 'projects', workspaceId, status] as const,
  project: (workspaceId: string, projectId: string) =>
    ['planning', 'project', workspaceId, projectId] as const,
  milestones: (workspaceId: string, projectId: string) =>
    ['planning', 'milestones', workspaceId, projectId] as const,
  cycles: (workspaceId: string) => ['planning', 'cycles', workspaceId] as const,
  relations: (todoId: string) => ['planning', 'relations', todoId] as const,
  savedViews: ['planning', 'savedViews'] as const,
  favorites: ['planning', 'favorites'] as const,
  roles: (workspaceId: string) => ['planning', 'roles', workspaceId] as const,
  memberPermissions: (workspaceId: string, userId: string) =>
    ['planning', 'memberPermissions', workspaceId, userId] as const,
}

// --- Projects ---

export function useProjectsQuery(workspaceId: MaybeRefOrGetter<string>, status = '') {
  return useQuery({
    queryKey: computed(() => planningKeys.projects(toValue(workspaceId), status)),
    queryFn: () =>
      apiRequest<Paged<Project>>(`/workspaces/${toValue(workspaceId)}/projects`, {
        query: { status, pageSize: 50 },
      }),
    enabled: computed(() => Boolean(toValue(workspaceId))),
    placeholderData: (previous) => previous,
  })
}

export function useProjectQuery(workspaceId: string, projectId: string) {
  return useQuery({
    queryKey: planningKeys.project(workspaceId, projectId),
    queryFn: () => apiRequest<Project>(`/workspaces/${workspaceId}/projects/${projectId}`),
    enabled: Boolean(workspaceId) && Boolean(projectId),
  })
}

export interface ProjectInput {
  name: string
  description?: string | null
  status?: ProjectStatus
  leadUserId?: string | null
  targetDate?: string | null
  color?: string | null
}

export function useCreateProjectMutation(workspaceId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: ProjectInput) =>
      apiRequest<Project>(`/workspaces/${workspaceId}/projects`, { method: 'POST', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['planning', 'projects', workspaceId] }),
  })
}

export function useUpdateProjectMutation(workspaceId: string, projectId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: ProjectInput) =>
      apiRequest<Project>(`/workspaces/${workspaceId}/projects/${projectId}`, {
        method: 'PATCH',
        body: input,
      }),
    onSuccess: () => {
      client.invalidateQueries({ queryKey: ['planning', 'projects', workspaceId] })
      client.invalidateQueries({ queryKey: planningKeys.project(workspaceId, projectId) })
    },
  })
}

export function useDeleteProjectMutation(workspaceId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (projectId: string) =>
      apiRequest<void>(`/workspaces/${workspaceId}/projects/${projectId}`, { method: 'DELETE' }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['planning', 'projects', workspaceId] }),
  })
}

// --- Milestones ---

export function useMilestonesQuery(
  workspaceId: MaybeRefOrGetter<string>,
  projectId: MaybeRefOrGetter<string>,
) {
  return useQuery({
    queryKey: computed(() => planningKeys.milestones(toValue(workspaceId), toValue(projectId))),
    queryFn: () =>
      apiRequest<Milestone[]>(
        `/workspaces/${toValue(workspaceId)}/projects/${toValue(projectId)}/milestones`,
      ),
    enabled: computed(() => Boolean(toValue(workspaceId)) && Boolean(toValue(projectId))),
  })
}

export interface MilestoneInput {
  name: string
  description?: string | null
  targetDate?: string | null
  status?: MilestoneStatus
}

export function useCreateMilestoneMutation(workspaceId: string, projectId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: MilestoneInput) =>
      apiRequest<Milestone>(`/workspaces/${workspaceId}/projects/${projectId}/milestones`, {
        method: 'POST',
        body: input,
      }),
    onSuccess: () =>
      client.invalidateQueries({ queryKey: planningKeys.milestones(workspaceId, projectId) }),
  })
}

export function useUpdateMilestoneMutation(workspaceId: string, projectId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: MilestoneInput & { milestoneId: string }) =>
      apiRequest<Milestone>(
        `/workspaces/${workspaceId}/projects/${projectId}/milestones/${input.milestoneId}`,
        { method: 'PATCH', body: input },
      ),
    onSuccess: () =>
      client.invalidateQueries({ queryKey: planningKeys.milestones(workspaceId, projectId) }),
  })
}

export function useDeleteMilestoneMutation(workspaceId: string, projectId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (milestoneId: string) =>
      apiRequest<void>(
        `/workspaces/${workspaceId}/projects/${projectId}/milestones/${milestoneId}`,
        { method: 'DELETE' },
      ),
    onSuccess: () =>
      client.invalidateQueries({ queryKey: planningKeys.milestones(workspaceId, projectId) }),
  })
}

// --- Cycles ---

export function useCyclesQuery(workspaceId: MaybeRefOrGetter<string>) {
  return useQuery({
    queryKey: computed(() => planningKeys.cycles(toValue(workspaceId))),
    queryFn: () => apiRequest<Cycle[]>(`/workspaces/${toValue(workspaceId)}/cycles`),
    enabled: computed(() => Boolean(toValue(workspaceId))),
  })
}

export interface CycleInput {
  name: string
  startsOn: string
  endsOn: string
}

export function useCreateCycleMutation(workspaceId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: CycleInput) =>
      apiRequest<Cycle>(`/workspaces/${workspaceId}/cycles`, { method: 'POST', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: planningKeys.cycles(workspaceId) }),
  })
}

export function useUpdateCycleMutation(workspaceId: string, cycleId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: CycleInput) =>
      apiRequest<Cycle>(`/workspaces/${workspaceId}/cycles/${cycleId}`, {
        method: 'PATCH',
        body: input,
      }),
    onSuccess: () => client.invalidateQueries({ queryKey: planningKeys.cycles(workspaceId) }),
  })
}

export function useDeleteCycleMutation(workspaceId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (cycleId: string) =>
      apiRequest<void>(`/workspaces/${workspaceId}/cycles/${cycleId}`, { method: 'DELETE' }),
    onSuccess: () => client.invalidateQueries({ queryKey: planningKeys.cycles(workspaceId) }),
  })
}

// --- Todo relations + planning ---

export function useTodoRelationsQuery(todoId: string) {
  return useQuery({
    queryKey: planningKeys.relations(todoId),
    queryFn: () => apiRequest<TodoRelation[]>(`/todos/${todoId}/relations`),
    enabled: Boolean(todoId),
  })
}

export function useAddRelationMutation(todoId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { targetTodoId: string; type: TodoRelationType }) =>
      apiRequest<TodoRelation>(`/todos/${todoId}/relations`, { method: 'POST', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: planningKeys.relations(todoId) }),
  })
}

export function useRemoveRelationMutation(todoId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (relationId: string) =>
      apiRequest<void>(`/todos/${todoId}/relations/${relationId}`, { method: 'DELETE' }),
    onSuccess: () => client.invalidateQueries({ queryKey: planningKeys.relations(todoId) }),
  })
}

export interface TodoPlanningInput {
  projectId?: string | null
  milestoneId?: string | null
  cycleId?: string | null
  estimate?: number | null
}

export function useSetTodoPlanningMutation(todoId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: TodoPlanningInput) =>
      apiRequest<TodoPlanning>(`/todos/${todoId}/planning`, { method: 'PATCH', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['todos', 'detail', todoId] }),
  })
}

// --- Saved views + favorites ---

export function useSavedViewsQuery() {
  return useQuery({
    queryKey: planningKeys.savedViews,
    queryFn: () => apiRequest<SavedView[]>('/saved-views'),
  })
}

export function useCreateSavedViewMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { name: string; filter: unknown; workspaceId?: string | null }) =>
      apiRequest<SavedView>('/saved-views', { method: 'POST', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: planningKeys.savedViews }),
  })
}

export function useDeleteSavedViewMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => apiRequest<void>(`/saved-views/${id}`, { method: 'DELETE' }),
    onSuccess: () => client.invalidateQueries({ queryKey: planningKeys.savedViews }),
  })
}

export function useFavoritesQuery() {
  return useQuery({
    queryKey: planningKeys.favorites,
    queryFn: () => apiRequest<Favorite[]>('/favorites'),
  })
}

export function useAddFavoriteMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { entityType: FavoriteEntityType; entityId: string }) =>
      apiRequest<Favorite>(`/favorites/${input.entityType}/${input.entityId}`, { method: 'PUT' }),
    onSuccess: () => client.invalidateQueries({ queryKey: planningKeys.favorites }),
  })
}

export function useRemoveFavoriteMutation() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { entityType: FavoriteEntityType; entityId: string }) =>
      apiRequest<void>(`/favorites/${input.entityType}/${input.entityId}`, { method: 'DELETE' }),
    onSuccess: () => client.invalidateQueries({ queryKey: planningKeys.favorites }),
  })
}

// --- Access control: custom roles, assignment and grants ---

export function useWorkspaceRolesQuery(workspaceId: string) {
  return useQuery({
    queryKey: planningKeys.roles(workspaceId),
    queryFn: () => apiRequest<WorkspaceRoles>(`/workspaces/${workspaceId}/roles`),
    enabled: Boolean(workspaceId),
  })
}

export function useCreateWorkspaceRoleMutation(workspaceId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { name: string; description?: string | null; permissions: string[] }) =>
      apiRequest<WorkspaceCustomRole>(`/workspaces/${workspaceId}/roles`, {
        method: 'POST',
        body: input,
      }),
    onSuccess: () => client.invalidateQueries({ queryKey: planningKeys.roles(workspaceId) }),
  })
}

export function useUpdateWorkspaceRoleMutation(workspaceId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: {
      roleId: string
      name: string
      description?: string | null
      permissions: string[]
    }) =>
      apiRequest<WorkspaceCustomRole>(`/workspaces/${workspaceId}/roles/${input.roleId}`, {
        method: 'PATCH',
        body: { name: input.name, description: input.description, permissions: input.permissions },
      }),
    onSuccess: () => client.invalidateQueries({ queryKey: planningKeys.roles(workspaceId) }),
  })
}

export function useDeleteWorkspaceRoleMutation(workspaceId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (roleId: string) =>
      apiRequest<void>(`/workspaces/${workspaceId}/roles/${roleId}`, { method: 'DELETE' }),
    onSuccess: () => client.invalidateQueries({ queryKey: planningKeys.roles(workspaceId) }),
  })
}

export function useMemberPermissionsQuery(
  workspaceId: MaybeRefOrGetter<string>,
  userId: MaybeRefOrGetter<string>,
) {
  return useQuery({
    queryKey: computed(() => planningKeys.memberPermissions(toValue(workspaceId), toValue(userId))),
    queryFn: () =>
      apiRequest<MemberPermissions>(
        `/workspaces/${toValue(workspaceId)}/members/${toValue(userId)}/permissions`,
      ),
    enabled: computed(() => Boolean(toValue(workspaceId)) && Boolean(toValue(userId))),
  })
}

export function useAssignMemberRoleMutation(workspaceId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { userId: string; role: WorkspaceRole; customRoleId: string | null }) =>
      apiRequest<unknown>(`/workspaces/${workspaceId}/members/${input.userId}/role`, {
        method: 'PUT',
        body: { role: input.role, customRoleId: input.customRoleId },
      }),
    onSuccess: (_data, variables) => {
      client.invalidateQueries({ queryKey: ['workspaces', 'members', workspaceId] })
      client.invalidateQueries({
        queryKey: planningKeys.memberPermissions(workspaceId, variables.userId),
      })
    },
  })
}

export function useReplaceMemberGrantsMutation(workspaceId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: {
      userId: string
      grants: { permission: string; effect: 'Grant' | 'Deny' }[]
    }) =>
      apiRequest<unknown>(`/workspaces/${workspaceId}/members/${input.userId}/grants`, {
        method: 'PUT',
        body: { grants: input.grants },
      }),
    onSuccess: (_data, variables) =>
      client.invalidateQueries({
        queryKey: planningKeys.memberPermissions(workspaceId, variables.userId),
      }),
  })
}
