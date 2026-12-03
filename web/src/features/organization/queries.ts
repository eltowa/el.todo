import { useMutation, useQuery, useQueryClient } from '@tanstack/vue-query'
import { apiRequest } from '@/shared/api/client'
import type { OrganizationItem, Paged } from '@/shared/api/types'

export type OrganizationKind = 'categories' | 'tags'

export const organizationKeys = {
  all: ['organization'] as const,
  list: (kind: OrganizationKind, workspaceId: string | null) =>
    ['organization', kind, { workspaceId }] as const,
}

export function useOrganizationListQuery(kind: OrganizationKind, workspaceId: string | null) {
  return useQuery({
    queryKey: organizationKeys.list(kind, workspaceId),
    queryFn: () =>
      apiRequest<Paged<OrganizationItem>>(`/${kind}`, {
        query: { workspaceId: workspaceId ?? undefined, pageSize: 100 },
      }),
  })
}

export function useCreateOrganizationItemMutation(kind: OrganizationKind) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { name: string; workspaceId: string | null; color: string | null }) =>
      apiRequest<OrganizationItem>(`/${kind}`, { method: 'POST', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: organizationKeys.all }),
  })
}

export function useUpdateOrganizationItemMutation(kind: OrganizationKind) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { id: string; ifMatch: string; name: string; color: string | null }) =>
      apiRequest<OrganizationItem>(`/${kind}/${input.id}`, {
        method: 'PATCH',
        body: { name: input.name, color: input.color },
        headers: { 'If-Match': input.ifMatch },
      }),
    onSuccess: () => client.invalidateQueries({ queryKey: organizationKeys.all }),
  })
}

export function useDeleteOrganizationItemMutation(kind: OrganizationKind) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => apiRequest<void>(`/${kind}/${id}`, { method: 'DELETE' }),
    onSuccess: () => client.invalidateQueries({ queryKey: organizationKeys.all }),
  })
}
