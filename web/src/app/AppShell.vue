<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { RouterLink, RouterView, useRoute, useRouter } from 'vue-router'
import { configureI18n, t } from '@/shared/i18n'
import { useQuery } from '@tanstack/vue-query'
import Button from 'primevue/button'
import Menu from 'primevue/menu'
import Badge from 'primevue/badge'
import ThemeToggle from '@/shared/ui/ThemeToggle.vue'
import { useSessionStore } from '@/shared/auth/session'
import { useLogoutMutation } from '@/shared/auth/queries'
import { useUnreadCountQuery } from '@/features/notifications/queries'
import { apiRequest } from '@/shared/api/client'
import type { Paged } from '@/shared/api/types'

const session = useSessionStore()
const router = useRouter()
const route = useRoute()

const userMenu = ref<InstanceType<typeof Menu> | null>(null)
const unread = useUnreadCountQuery()
const logout = useLogoutMutation()

const isAdmin = useQuery({
  queryKey: ['session', 'isAdmin'],
  queryFn: async () => {
    try {
      await apiRequest<Paged<unknown>>('/admin/users', { query: { pageSize: 1 } })
      return true
    } catch {
      return false
    }
  },
  retry: false,
  staleTime: 5 * 60_000,
})

const unreadCount = computed(() => unread.data.value?.count ?? 0)

watch(
  () => session.user,
  (user) => configureI18n(user?.locale, user?.timeZoneId),
  { immediate: true },
)

const menuItems = computed(() => [
  {
    label: session.displayName,
    items: [
      {
        label: t('action.profile'),
        icon: 'pi pi-user',
        command: () => router.push({ name: 'profile' }),
      },
      { label: t('action.signOut'), icon: 'pi pi-sign-out', command: () => doLogout() },
    ],
  },
])

const navItems = computed(() => {
  const items = [
    { name: 'dashboard', label: t('nav.dashboard'), icon: 'pi pi-chart-line' },
    { name: 'todos', label: t('nav.todos'), icon: 'pi pi-check-square' },
    { name: 'assigned', label: t('nav.assigned'), icon: 'pi pi-user-plus' },
    { name: 'workspaces', label: t('nav.workspaces'), icon: 'pi pi-users' },
    { name: 'invitations', label: t('nav.invitations'), icon: 'pi pi-envelope' },
    { name: 'organization', label: t('nav.organization'), icon: 'pi pi-tags' },
    { name: 'saved-views', label: t('nav.savedViews'), icon: 'pi pi-bookmark' },
    { name: 'notifications', label: t('nav.notifications'), icon: 'pi pi-bell' },
  ]
  if (isAdmin.data.value === true) {
    items.push({ name: 'admin-users', label: t('nav.admin'), icon: 'pi pi-shield' })
  }
  return items
})

async function doLogout(): Promise<void> {
  try {
    await logout.mutateAsync()
  } finally {
    session.clear()
    await router.push({ name: 'login' })
  }
}

function isActive(name: string): boolean {
  return route.name === name
}
</script>

<template>
  <div class="shell">
    <a class="skip-link" href="#main-content">{{ t('a11y.skipToContent') }}</a>
    <aside class="shell__nav" :aria-label="t('a11y.primaryNav')">
      <div class="shell__brand">
        <i class="pi pi-check-circle" aria-hidden="true" />
        <span>{{ t('app.name') }}</span>
      </div>
      <nav>
        <ul>
          <li v-for="item in navItems" :key="item.name">
            <RouterLink
              :to="{ name: item.name }"
              :class="{ 'is-active': isActive(item.name) }"
              :aria-current="isActive(item.name) ? 'page' : undefined"
            >
              <i :class="item.icon" aria-hidden="true" />
              <span>{{ item.label }}</span>
              <Badge
                v-if="item.name === 'notifications' && unreadCount > 0"
                :value="String(unreadCount)"
                severity="danger"
              />
            </RouterLink>
          </li>
        </ul>
      </nav>
    </aside>

    <div class="shell__body">
      <header class="shell__header">
        <div class="shell__header-title">
          <span class="sr-only">Current section</span>
        </div>
        <div class="shell__header-actions">
          <RouterLink
            :to="{ name: 'notifications' }"
            class="shell__bell"
            :aria-label="t('action.notifications')"
          >
            <i class="pi pi-bell" aria-hidden="true" />
            <Badge v-if="unreadCount > 0" :value="String(unreadCount)" severity="danger" />
          </RouterLink>
          <ThemeToggle />
          <Button
            icon="pi pi-user"
            text
            rounded
            :aria-label="t('action.accountMenu')"
            @click="userMenu?.toggle($event)"
          />
          <Menu ref="userMenu" :model="menuItems" popup />
        </div>
      </header>

      <main id="main-content" class="shell__main" tabindex="-1">
        <RouterView />
      </main>
    </div>
  </div>
</template>

<style scoped>
.shell {
  display: grid;
  grid-template-columns: 260px 1fr;
  min-height: 100vh;
  background-color: var(--color-surface);
}

.skip-link {
  position: absolute;
  left: var(--space-4);
  top: -3rem;
  z-index: var(--z-toast);
  padding: var(--space-3) var(--space-4);
  background-color: var(--color-surface-raised);
  border: 1px solid var(--color-border);
  border-radius: var(--radius-md);
  transition: top var(--duration-fast) var(--ease-standard);
}

.skip-link:focus {
  top: var(--space-4);
}

.shell__nav {
  border-right: 1px solid var(--color-border);
  background-color: var(--color-surface-raised);
  padding: var(--space-5);
  display: flex;
  flex-direction: column;
  gap: var(--space-6);
}

.shell__brand {
  display: flex;
  align-items: center;
  gap: var(--space-3);
  font-weight: var(--font-weight-bold);
  font-size: var(--font-size-lg);
  color: var(--color-primary);
}

.shell__nav ul {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: var(--space-1);
}

.shell__nav a {
  display: flex;
  align-items: center;
  gap: var(--space-3);
  padding: var(--space-3) var(--space-4);
  border-radius: var(--radius-md);
  color: var(--color-text-muted);
  text-decoration: none;
}

.shell__nav a:hover {
  background-color: var(--color-surface-hover);
  color: var(--color-text);
  text-decoration: none;
}

.shell__nav a.is-active {
  background-color: var(--color-primary-soft);
  color: var(--color-primary);
  font-weight: var(--font-weight-medium);
}

.shell__nav a span {
  flex: 1;
}

.shell__body {
  display: flex;
  flex-direction: column;
  min-width: 0;
}

.shell__header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: var(--space-4) var(--space-7);
  border-bottom: 1px solid var(--color-border);
  background-color: var(--color-surface-raised);
  position: sticky;
  top: 0;
  z-index: var(--z-sticky);
}

.shell__header-actions {
  display: flex;
  align-items: center;
  gap: var(--space-3);
}

.shell__bell {
  position: relative;
  display: inline-flex;
  padding: var(--space-3);
  border-radius: var(--radius-md);
  color: var(--color-text-muted);
}

.shell__bell:hover {
  background-color: var(--color-surface-hover);
}

.shell__main {
  padding: var(--space-7);
  max-width: 1200px;
  width: 100%;
}

@media (max-width: 860px) {
  .shell {
    grid-template-columns: 1fr;
  }

  .shell__nav {
    border-right: none;
    border-bottom: 1px solid var(--color-border);
  }
}
</style>
