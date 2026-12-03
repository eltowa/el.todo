import { describe, expect, it } from 'vitest'
import { router } from './router'

describe('router', () => {
  it('registers the primary application routes', () => {
    const names = router
      .getRoutes()
      .map((route) => route.name)
      .filter(Boolean)

    for (const expected of [
      'login',
      'register',
      'dashboard',
      'todos',
      'todo-detail',
      'assigned',
      'workspaces',
      'workspace',
      'projects',
      'project',
      'cycles',
      'workspace-roles',
      'saved-views',
      'organization',
      'notifications',
      'profile',
      'admin-users',
      'admin-audit',
    ]) {
      expect(names).toContain(expected)
    }
  })

  it('marks the admin routes and public routes with metadata', () => {
    const byName = new Map(router.getRoutes().map((route) => [route.name, route]))
    expect(byName.get('login')?.meta.public).toBe(true)
    expect(byName.get('admin-users')?.meta.admin).toBe(true)
    expect(byName.get('admin-audit')?.meta.admin).toBe(true)
  })
})
