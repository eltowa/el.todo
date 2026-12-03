<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { RouterLink } from 'vue-router'
import Tabs from 'primevue/tabs'
import TabList from 'primevue/tablist'
import Tab from 'primevue/tab'
import TabPanels from 'primevue/tabpanels'
import TabPanel from 'primevue/tabpanel'
import Button from 'primevue/button'
import DataTable from 'primevue/datatable'
import Column from 'primevue/column'
import ToggleSwitch from 'primevue/toggleswitch'
import Tag from 'primevue/tag'
import Message from 'primevue/message'
import PageHeader from '@/shared/ui/PageHeader.vue'
import AsyncSection from '@/shared/ui/AsyncSection.vue'
import { messageFor } from '@/shared/api/problem'
import { useToast } from 'primevue/usetoast'
import {
  useMarkAllReadMutation,
  useMarkReadMutation,
  useNotificationPreferencesQuery,
  useNotificationsQuery,
  useUnreadCountQuery,
  useUpdateNotificationPreferencesMutation,
} from './queries'
import type { Notification, NotificationPreference } from '@/shared/api/types'
import { formatDateTime } from '@/shared/i18n'

const toast = useToast()

const unreadOnly = ref(false)
const page = ref(1)
const pageSize = ref(25)
const error = ref<string | null>(null)

const notifications = useNotificationsQuery(unreadOnly.value, page.value, pageSize.value)
const unread = useUnreadCountQuery()
const markRead = useMarkReadMutation()
const markAllRead = useMarkAllReadMutation()
const preferences = useNotificationPreferencesQuery()
const updatePreferences = useUpdateNotificationPreferencesMutation()

const items = computed(() => notifications.data.value?.items ?? [])
const total = computed(() => notifications.data.value?.total ?? 0)
const unreadCount = computed(() => unread.data.value?.count ?? 0)
const localPreferences = ref<NotificationPreference[]>([])

watch(
  () => preferences.data.value,
  (value) => {
    if (value) localPreferences.value = value.map((p) => ({ ...p }))
  },
  { immediate: true },
)

watch(unreadOnly, () => {
  page.value = 1
})

async function markOne(notification: Notification): Promise<void> {
  error.value = null
  try {
    await markRead.mutateAsync(notification.id)
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function markEverything(): Promise<void> {
  error.value = null
  try {
    await markAllRead.mutateAsync()
    toast.add({ severity: 'success', summary: 'All notifications marked read', life: 2000 })
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function savePreferences(): Promise<void> {
  error.value = null
  try {
    await updatePreferences.mutateAsync(localPreferences.value)
    toast.add({ severity: 'success', summary: 'Preferences saved', life: 2000 })
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

function onPage(event: { page: number; rows: number }): void {
  page.value = event.page + 1
  pageSize.value = event.rows
}
</script>

<template>
  <div class="page">
    <PageHeader
      title="Notifications"
      subtitle="Assignments, mentions, reminders and account notices."
    >
      <template #actions>
        <Tag v-if="unreadCount > 0" :value="`${unreadCount} unread`" severity="danger" />
        <Button
          label="Mark all read"
          icon="pi pi-check"
          outlined
          :disabled="unreadCount === 0"
          :loading="markAllRead.isPending.value"
          @click="markEverything"
        />
      </template>
    </PageHeader>

    <Message v-if="error" severity="error" :closable="false">{{ error }}</Message>

    <Tabs value="inbox">
      <TabList>
        <Tab value="inbox">Inbox</Tab>
        <Tab value="preferences">Preferences</Tab>
      </TabList>
      <TabPanels>
        <TabPanel value="inbox">
          <div class="card panel">
            <label class="row">
              <ToggleSwitch v-model="unreadOnly" aria-label="Unread only" />
              <span>Unread only</span>
            </label>

            <AsyncSection
              :loading="notifications.isPending.value"
              :error="notifications.error.value"
              :empty="items.length === 0"
              empty-title="No notifications"
              empty-message="You are all caught up."
              @retry="notifications.refetch()"
            >
              <DataTable
                :value="items"
                :total-records="total"
                :rows="pageSize"
                :first="(page - 1) * pageSize"
                lazy
                paginator
                data-key="id"
                @page="onPage"
              >
                <Column field="title" header="Notification">
                  <template #body="{ data }">
                    <div class="notification" :class="{ 'notification--unread': !data.isRead }">
                      <div class="notification__head">
                        <strong>{{ data.title }}</strong>
                        <Tag :value="data.category" />
                      </div>
                      <p>{{ data.body }}</p>
                      <RouterLink v-if="data.linkPath" :to="data.linkPath">Open</RouterLink>
                    </div>
                  </template>
                </Column>
                <Column field="createdAt" header="When">
                  <template #body="{ data }">{{ formatDateTime(data.createdAt) }}</template>
                </Column>
                <Column header="Actions">
                  <template #body="{ data }">
                    <Button
                      v-if="!data.isRead"
                      label="Mark read"
                      text
                      size="small"
                      @click="markOne(data)"
                    />
                    <Tag v-else value="Read" severity="secondary" />
                  </template>
                </Column>
              </DataTable>
            </AsyncSection>
          </div>
        </TabPanel>

        <TabPanel value="preferences">
          <div class="card panel">
            <AsyncSection
              :loading="preferences.isPending.value"
              :error="preferences.error.value"
              @retry="preferences.refetch()"
            >
              <ul class="prefs">
                <li
                  v-for="preference in localPreferences"
                  :key="preference.category"
                  class="prefs__row"
                >
                  <div>
                    <strong>{{ preference.category }}</strong>
                    <Tag v-if="preference.mandatory" value="Mandatory" severity="warn" />
                  </div>
                  <label class="row">
                    <ToggleSwitch
                      v-model="preference.inAppEnabled"
                      :disabled="preference.mandatory"
                      aria-label="In-app"
                    />
                    <span>In-app</span>
                  </label>
                  <label class="row">
                    <ToggleSwitch
                      v-model="preference.emailEnabled"
                      :disabled="preference.mandatory"
                      aria-label="Email"
                    />
                    <span>Email</span>
                  </label>
                </li>
              </ul>
              <div>
                <Button
                  label="Save preferences"
                  :loading="updatePreferences.isPending.value"
                  @click="savePreferences"
                />
              </div>
            </AsyncSection>
          </div>
        </TabPanel>
      </TabPanels>
    </Tabs>
  </div>
</template>

<style scoped>
.panel {
  padding: var(--space-5);
  display: flex;
  flex-direction: column;
  gap: var(--space-4);
}

.notification {
  display: flex;
  flex-direction: column;
  gap: var(--space-2);
}

.notification__head {
  display: flex;
  align-items: center;
  gap: var(--space-3);
}

.notification p {
  margin: 0;
  color: var(--color-text-muted);
}

.notification--unread strong {
  color: var(--color-primary);
}

.prefs {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: var(--space-2);
}

.prefs__row {
  display: grid;
  grid-template-columns: 1fr auto auto;
  align-items: center;
  gap: var(--space-5);
  padding: var(--space-3) 0;
  border-bottom: 1px solid var(--color-border);
}

.prefs__row > div {
  display: flex;
  align-items: center;
  gap: var(--space-3);
}
</style>
