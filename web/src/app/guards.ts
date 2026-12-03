import type { Router } from 'vue-router'
import { apiRequest } from '@/shared/api/client'
import { queryClient } from '@/shared/api/queryClient'
import { sessionKeys } from '@/shared/auth/queries'
import { useSessionStore } from '@/shared/auth/session'
import type { CurrentUser } from '@/shared/api/types'

export function registerGuards(router: Router): void {
  router.beforeEach(async (to) => {
    if (to.meta.public === true) {
      return true
    }

    const session = useSessionStore()
    if (!session.isAuthenticated) {
      try {
        const user = await queryClient.ensureQueryData({
          queryKey: sessionKeys.currentUser,
          queryFn: () => apiRequest<CurrentUser>('/me'),
        })
        session.setUser(user)
      } catch {
        return { name: 'login', query: { redirect: to.fullPath } }
      }
    }

    return true
  })
}
