import { useQuery } from '@tanstack/vue-query'
import { apiBlob, apiRequest } from '@/shared/api/client'
import type { Dashboard, MemberSummaryRow, TrendResponse } from '@/shared/api/types'

export const reportingKeys = {
  dashboard: (scope: string, workspaceId?: string) =>
    ['reporting', 'dashboard', { scope, workspaceId }] as const,
  trends: (from: string, to: string, bucket: string, scope: string) =>
    ['reporting', 'trends', { from, to, bucket, scope }] as const,
  workspaceDashboard: (workspaceId: string) => ['reporting', 'workspace', workspaceId] as const,
  memberSummary: (workspaceId: string) => ['reporting', 'members', workspaceId] as const,
}

export function useDashboardQuery(scope: 'personal' | 'all', workspaceId?: string) {
  return useQuery({
    queryKey: reportingKeys.dashboard(scope, workspaceId),
    queryFn: () => apiRequest<Dashboard>('/dashboard', { query: { scope, workspaceId } }),
  })
}

export function useTrendsQuery(
  from: string,
  to: string,
  bucket: 'day' | 'week',
  scope: 'personal' | 'all',
) {
  return useQuery({
    queryKey: reportingKeys.trends(from, to, bucket, scope),
    queryFn: () =>
      apiRequest<TrendResponse>('/dashboard/trends', { query: { from, to, bucket, scope } }),
  })
}

export interface WorkspaceDashboard {
  workspaceId: string
  asOf: string
  totals: { total: number; completed: number; pending: number; overdue: number }
  memberCount: number
  activeMemberCount: number
}

export function useWorkspaceDashboardQuery(workspaceId: string) {
  return useQuery({
    queryKey: reportingKeys.workspaceDashboard(workspaceId),
    queryFn: () => apiRequest<WorkspaceDashboard>(`/workspaces/${workspaceId}/dashboard`),
    enabled: Boolean(workspaceId),
  })
}

export function useMemberSummaryQuery(workspaceId: string) {
  return useQuery({
    queryKey: reportingKeys.memberSummary(workspaceId),
    queryFn: () =>
      apiRequest<{ workspaceId: string; members: MemberSummaryRow[] }>(
        `/workspaces/${workspaceId}/reports/member-summary`,
      ),
    enabled: Boolean(workspaceId),
  })
}

export async function downloadTodosCsv(workspaceId?: string): Promise<Blob> {
  return apiBlob('/reports/todos.csv', workspaceId ? { workspaceId } : undefined)
}
