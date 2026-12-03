<script setup lang="ts">
import { computed, reactive, ref } from 'vue'
import { useRoute } from 'vue-router'
import Button from 'primevue/button'
import Checkbox from 'primevue/checkbox'
import DataTable from 'primevue/datatable'
import Column from 'primevue/column'
import Dialog from 'primevue/dialog'
import InputText from 'primevue/inputtext'
import Textarea from 'primevue/textarea'
import Tag from 'primevue/tag'
import PageHeader from '@/shared/ui/PageHeader.vue'
import AsyncSection from '@/shared/ui/AsyncSection.vue'
import { messageFor } from '@/shared/api/problem'
import { useToast } from 'primevue/usetoast'
import {
  useCreateWorkspaceRoleMutation,
  useDeleteWorkspaceRoleMutation,
  useUpdateWorkspaceRoleMutation,
  useWorkspaceRolesQuery,
} from '@/features/planning/queries'
import type { WorkspaceCustomRole } from '@/shared/api/types'

const route = useRoute()
const toast = useToast()

const workspaceId = String(route.params.workspaceId)
const roles = useWorkspaceRolesQuery(workspaceId)
const createRole = useCreateWorkspaceRoleMutation(workspaceId)
const updateRole = useUpdateWorkspaceRoleMutation(workspaceId)
const deleteRole = useDeleteWorkspaceRoleMutation(workspaceId)

const ALL_PERMISSIONS = [
  'WorkspaceUpdate',
  'WorkspaceArchive',
  'WorkspaceDelete',
  'WorkspaceTransfer',
  'MembersView',
  'MembersInvite',
  'MembersManage',
  'TodoView',
  'TodoCreate',
  'TodoUpdate',
  'TodoComplete',
  'TodoDelete',
  'TodoAssign',
  'CommentCreate',
  'CommentModerate',
  'OrganizationManage',
  'ReportsView',
  'ReportsMembers',
  'ReportsExport',
]

const dialogVisible = ref(false)
const error = ref<string | null>(null)
const editing = ref<WorkspaceCustomRole | null>(null)
const form = reactive<{ name: string; description: string; permissions: string[] }>({
  name: '',
  description: '',
  permissions: [],
})

const builtIn = computed(() => roles.data.value?.builtIn ?? [])
const custom = computed(() => roles.data.value?.custom ?? [])

function openCreate(): void {
  editing.value = null
  form.name = ''
  form.description = ''
  form.permissions = []
  error.value = null
  dialogVisible.value = true
}

function openEdit(role: WorkspaceCustomRole): void {
  editing.value = role
  form.name = role.name
  form.description = role.description ?? ''
  form.permissions = [...role.permissions]
  error.value = null
  dialogVisible.value = true
}

async function submit(): Promise<void> {
  error.value = null
  const payload = {
    name: form.name,
    description: form.description || null,
    permissions: form.permissions,
  }
  try {
    if (editing.value) {
      await updateRole.mutateAsync({ roleId: editing.value.id, ...payload })
      toast.add({ severity: 'success', summary: 'Role updated', life: 2000 })
    } else {
      await createRole.mutateAsync(payload)
      toast.add({ severity: 'success', summary: 'Role created', life: 2000 })
    }
    dialogVisible.value = false
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function remove(role: WorkspaceCustomRole): Promise<void> {
  try {
    await deleteRole.mutateAsync(role.id)
    toast.add({ severity: 'success', summary: 'Role deleted', life: 2000 })
  } catch (caught) {
    toast.add({ severity: 'error', summary: messageFor(caught), life: 4000 })
  }
}
</script>

<template>
  <div class="page">
    <PageHeader
      title="Roles & permissions"
      subtitle="Define custom roles and the permissions they grant."
    >
      <template #actions>
        <Button label="New role" icon="pi pi-plus" @click="openCreate" />
      </template>
    </PageHeader>

    <AsyncSection
      :loading="roles.isPending.value"
      :error="roles.error.value"
      @retry="roles.refetch()"
    >
      <section class="card section">
        <h2 class="section__title">Built-in roles</h2>
        <DataTable :value="builtIn" data-key="role">
          <Column field="role" header="Role">
            <template #body="{ data }"><Tag :value="data.role" severity="info" /></template>
          </Column>
          <Column header="Permissions">
            <template #body="{ data }"
              ><span class="muted">{{ data.permissions.length }} granted</span></template
            >
          </Column>
        </DataTable>
      </section>

      <section class="card section">
        <h2 class="section__title">Custom roles</h2>
        <DataTable :value="custom" data-key="id">
          <Column field="name" header="Role" />
          <Column field="description" header="Description">
            <template #body="{ data }">{{ data.description ?? '—' }}</template>
          </Column>
          <Column header="Permissions">
            <template #body="{ data }"
              ><span class="muted">{{ data.permissions.length }} granted</span></template
            >
          </Column>
          <Column header="Actions">
            <template #body="{ data }">
              <div class="row">
                <Button label="Edit" icon="pi pi-pencil" text @click="openEdit(data)" />
                <Button
                  label="Delete"
                  icon="pi pi-trash"
                  text
                  severity="danger"
                  @click="remove(data)"
                />
              </div>
            </template>
          </Column>
          <template #empty>No custom roles yet.</template>
        </DataTable>
      </section>
    </AsyncSection>

    <Dialog
      v-model:visible="dialogVisible"
      :header="editing ? 'Edit role' : 'New role'"
      modal
      :style="{ width: '36rem' }"
    >
      <div class="stack">
        <p v-if="error" class="error">{{ error }}</p>
        <label class="field"
          ><span>Name</span><InputText v-model="form.name" maxlength="50" required
        /></label>
        <label class="field"
          ><span>Description</span><Textarea v-model="form.description" rows="2" maxlength="200"
        /></label>
        <div class="field">
          <span>Permissions</span>
          <div class="grid">
            <label v-for="permission in ALL_PERMISSIONS" :key="permission" class="row">
              <Checkbox v-model="form.permissions" :value="permission" />
              <span>{{ permission }}</span>
            </label>
          </div>
        </div>
      </div>
      <template #footer>
        <Button label="Cancel" text @click="dialogVisible = false" />
        <Button
          label="Save"
          :loading="createRole.isPending.value || updateRole.isPending.value"
          @click="submit"
        />
      </template>
    </Dialog>
  </div>
</template>

<style scoped>
.section {
  padding: var(--space-5);
  display: flex;
  flex-direction: column;
  gap: var(--space-3);
  margin-bottom: var(--space-4);
}

.section__title {
  margin: 0;
  font-size: var(--font-size-lg);
}

.grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: var(--space-2);
}

.row {
  display: flex;
  align-items: center;
  gap: var(--space-2);
}

.field {
  display: flex;
  flex-direction: column;
  gap: var(--space-2);
  font-size: var(--font-size-sm);
  font-weight: var(--font-weight-medium);
}

.error {
  margin: 0;
  color: var(--color-danger);
}
</style>
