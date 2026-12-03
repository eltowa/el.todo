import { defineStore } from 'pinia'
import { computed, ref } from 'vue'
import type { CurrentUser, WorkspaceAccess } from '@/shared/api/types'

const WORKSPACE_KEY = 'el.todo.activeWorkspace'

export const useSessionStore = defineStore('session', () => {
  const user = ref<CurrentUser | null>(null)
  const activeWorkspaceId = ref<string | null>(localStorage.getItem(WORKSPACE_KEY))
  const workspaceAccess = ref<WorkspaceAccess | null>(null)

  const isAuthenticated = computed(() => user.value !== null)
  const isAdmin = computed(() => false)
  const displayName = computed(() => user.value?.displayName ?? '')

  function setUser(next: CurrentUser | null): void {
    user.value = next
  }

  function setWorkspaceAccess(access: WorkspaceAccess | null): void {
    workspaceAccess.value = access
  }

  function setActiveWorkspace(workspaceId: string | null): void {
    activeWorkspaceId.value = workspaceId
    if (workspaceId) {
      localStorage.setItem(WORKSPACE_KEY, workspaceId)
    } else {
      localStorage.removeItem(WORKSPACE_KEY)
    }
  }

  function hasPermission(permission: string): boolean {
    return workspaceAccess.value?.permissions.includes(permission) ?? false
  }

  function clear(): void {
    user.value = null
    workspaceAccess.value = null
  }

  return {
    user,
    activeWorkspaceId,
    workspaceAccess,
    isAuthenticated,
    isAdmin,
    displayName,
    setUser,
    setWorkspaceAccess,
    setActiveWorkspace,
    hasPermission,
    clear,
  }
})
