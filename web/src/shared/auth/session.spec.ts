import { beforeEach, describe, expect, it } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useSessionStore } from './session'

beforeEach(() => {
  setActivePinia(createPinia())
  localStorage.clear()
})

describe('session store', () => {
  it('sets and clears the signed-in user', () => {
    const store = useSessionStore()
    expect(store.isAuthenticated).toBe(false)

    store.setUser({
      id: 'u1',
      email: 'a@example.com',
      displayName: 'An Nguyen',
      emailConfirmed: true,
      timeZoneId: 'UTC',
      locale: 'en',
      mfaEnabled: false,
      hasPassword: true,
      status: 'Active',
    })

    expect(store.isAuthenticated).toBe(true)
    expect(store.displayName).toBe('An Nguyen')

    store.clear()
    expect(store.isAuthenticated).toBe(false)
    expect(store.displayName).toBe('')
  })

  it('tracks workspace access and permissions', () => {
    const store = useSessionStore()
    expect(store.hasPermission('TodoView')).toBe(false)

    store.setWorkspaceAccess({
      role: 'Member',
      customRoleId: null,
      permissions: ['TodoView'],
      grants: [],
    })
    expect(store.hasPermission('TodoView')).toBe(true)
    expect(store.hasPermission('WorkspaceDelete')).toBe(false)
  })

  it('persists and clears the active workspace', () => {
    const store = useSessionStore()
    store.setActiveWorkspace('w1')
    expect(store.activeWorkspaceId).toBe('w1')
    expect(localStorage.getItem('el.todo.activeWorkspace')).toBe('w1')

    store.setActiveWorkspace(null)
    expect(store.activeWorkspaceId).toBeNull()
    expect(localStorage.getItem('el.todo.activeWorkspace')).toBeNull()
  })
})
