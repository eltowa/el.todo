<script setup lang="ts">
import { computed, ref } from 'vue'
import DataTable from 'primevue/datatable'
import Column from 'primevue/column'
import Button from 'primevue/button'
import Dialog from 'primevue/dialog'
import InputText from 'primevue/inputtext'
import Textarea from 'primevue/textarea'
import Select from 'primevue/select'
import Checkbox from 'primevue/checkbox'
import Tag from 'primevue/tag'
import Message from 'primevue/message'
import PageHeader from '@/shared/ui/PageHeader.vue'
import AsyncSection from '@/shared/ui/AsyncSection.vue'
import { messageFor } from '@/shared/api/problem'
import { useToast } from 'primevue/usetoast'
import {
  useAdminUserQuery,
  useAdminUsersQuery,
  useAssignRolesMutation,
  useDisableUserMutation,
  useReactivateUserMutation,
} from './queries'
import type { AdminUserRow } from '@/shared/api/types'
import { formatDate } from '@/shared/i18n'

const toast = useToast()

const q = ref('')
const status = ref('')
const page = ref(1)
const pageSize = ref(25)
const error = ref<string | null>(null)

const users = useAdminUsersQuery(q.value, status.value, page.value, pageSize.value)
const disableUser = useDisableUserMutation()
const reactivateUser = useReactivateUserMutation()
const assignRoles = useAssignRolesMutation()

const selectedId = ref<string | null>(null)
const details = useAdminUserQuery(selectedId.value ?? '')
const detailsVisible = ref(false)
const disableVisible = ref(false)
const rolesVisible = ref(false)
const disableReason = ref('')
const roleSelection = ref<string[]>([])
const target = ref<AdminUserRow | null>(null)

const allRoles = ['StandardUser', 'SupportAdministrator', 'PlatformAdministrator']
const statusOptions = [
  { label: 'Any status', value: '' },
  { label: 'Active', value: 'Active' },
  { label: 'Disabled', value: 'Disabled' },
  { label: 'Pending deletion', value: 'PendingDeletion' },
]

const items = computed(() => users.data.value?.items ?? [])
const total = computed(() => users.data.value?.total ?? 0)

function severity(status: string): string {
  return status === 'Active' ? 'success' : status === 'Disabled' ? 'warn' : 'danger'
}

function search(): void {
  page.value = 1
  users.refetch()
}

function openDetails(user: AdminUserRow): void {
  selectedId.value = user.id
  detailsVisible.value = true
}

function openDisable(user: AdminUserRow): void {
  target.value = user
  disableReason.value = ''
  disableVisible.value = true
}

function openRoles(user: AdminUserRow): void {
  target.value = user
  roleSelection.value = ['StandardUser']
  rolesVisible.value = true
  selectedId.value = user.id
}

async function submitDisable(): Promise<void> {
  if (!target.value) return
  error.value = null
  try {
    await disableUser.mutateAsync({ id: target.value.id, reason: disableReason.value })
    disableVisible.value = false
    toast.add({ severity: 'success', summary: 'User disabled', life: 2000 })
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function reactivate(user: AdminUserRow): Promise<void> {
  error.value = null
  try {
    await reactivateUser.mutateAsync(user.id)
    toast.add({ severity: 'success', summary: 'User reactivated', life: 2000 })
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function submitRoles(): Promise<void> {
  if (!target.value) return
  error.value = null
  const roles = roleSelection.value.includes('StandardUser')
    ? roleSelection.value
    : ['StandardUser', ...roleSelection.value]
  try {
    await assignRoles.mutateAsync({ id: target.value.id, roles })
    rolesVisible.value = false
    toast.add({ severity: 'success', summary: 'Roles updated', life: 2000 })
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
    <PageHeader title="Administration" subtitle="Search users and manage accounts and roles." />

    <Message v-if="error" severity="error" :closable="false">{{ error }}</Message>

    <div class="filters card">
      <InputText
        v-model="q"
        placeholder="Search by email or name"
        aria-label="Search users"
        @keyup.enter="search"
      />
      <Select
        v-model="status"
        :options="statusOptions"
        option-label="label"
        option-value="value"
        aria-label="Status"
        @change="search"
      />
      <Button label="Search" icon="pi pi-search" @click="search" />
    </div>

    <AsyncSection
      :loading="users.isPending.value"
      :error="users.error.value"
      :empty="items.length === 0"
      empty-title="No users found"
      @retry="users.refetch()"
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
        <Column field="displayName" header="Name" />
        <Column field="email" header="Email" />
        <Column field="status" header="Status">
          <template #body="{ data }"
            ><Tag :value="data.status" :severity="severity(data.status)"
          /></template>
        </Column>
        <Column field="createdAt" header="Created">
          <template #body="{ data }">{{ formatDate(data.createdAt) }}</template>
        </Column>
        <Column header="Actions">
          <template #body="{ data }">
            <div class="row">
              <Button label="Details" text size="small" @click="openDetails(data)" />
              <Button label="Roles" text size="small" @click="openRoles(data)" />
              <Button
                v-if="data.status === 'Disabled'"
                label="Reactivate"
                text
                size="small"
                @click="reactivate(data)"
              />
              <Button
                v-else
                label="Disable"
                text
                size="small"
                severity="danger"
                @click="openDisable(data)"
              />
            </div>
          </template>
        </Column>
      </DataTable>
    </AsyncSection>

    <Dialog
      v-model:visible="detailsVisible"
      header="User details"
      modal
      :style="{ width: '32rem' }"
    >
      <AsyncSection
        :loading="details.isPending.value"
        :error="details.error.value"
        @retry="details.refetch()"
      >
        <dl class="details">
          <dt>Name</dt>
          <dd>{{ details.data.value?.displayName }}</dd>
          <dt>Email</dt>
          <dd>{{ details.data.value?.email ?? '—' }}</dd>
          <dt>Status</dt>
          <dd><Tag :value="details.data.value?.status ?? ''" /></dd>
          <dt>Email confirmed</dt>
          <dd>{{ details.data.value?.emailConfirmed ? 'Yes' : 'No' }}</dd>
          <dt>MFA</dt>
          <dd>{{ details.data.value?.mfaEnabled ? 'Enabled' : 'Disabled' }}</dd>
          <dt>Roles</dt>
          <dd>{{ details.data.value?.roles.join(', ') }}</dd>
          <dt>Sessions</dt>
          <dd>{{ details.data.value?.sessionCount }}</dd>
          <dt>Workspaces</dt>
          <dd>{{ details.data.value?.workspaceCount }}</dd>
        </dl>
      </AsyncSection>
    </Dialog>

    <Dialog
      v-model:visible="disableVisible"
      header="Disable user"
      modal
      :style="{ width: '28rem' }"
    >
      <div class="stack">
        <p class="muted">The user will be signed out and unable to authenticate.</p>
        <label class="field"
          ><span>Reason</span><Textarea v-model="disableReason" rows="3" maxlength="500"
        /></label>
      </div>
      <template #footer>
        <Button label="Cancel" text @click="disableVisible = false" />
        <Button
          label="Disable"
          severity="danger"
          :loading="disableUser.isPending.value"
          @click="submitDisable"
        />
      </template>
    </Dialog>

    <Dialog v-model:visible="rolesVisible" header="Assign roles" modal :style="{ width: '28rem' }">
      <div class="stack">
        <label v-for="role in allRoles" :key="role" class="row">
          <Checkbox v-model="roleSelection" :value="role" :disabled="role === 'StandardUser'" />
          <span>{{ role }}</span>
        </label>
      </div>
      <template #footer>
        <Button label="Cancel" text @click="rolesVisible = false" />
        <Button label="Save roles" :loading="assignRoles.isPending.value" @click="submitRoles" />
      </template>
    </Dialog>
  </div>
</template>

<style scoped>
.filters {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--space-4);
  padding: var(--space-4);
}

.field {
  display: flex;
  flex-direction: column;
  gap: var(--space-2);
  font-size: var(--font-size-sm);
  font-weight: var(--font-weight-medium);
}

.details {
  display: grid;
  grid-template-columns: 10rem 1fr;
  gap: var(--space-2) var(--space-4);
  margin: 0;
}

.details dt {
  color: var(--color-text-muted);
}

.details dd {
  margin: 0;
}
</style>
