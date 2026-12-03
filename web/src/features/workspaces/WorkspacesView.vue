<script setup lang="ts">
import { computed, reactive, ref } from 'vue'
import { useRouter } from 'vue-router'
import DataTable from 'primevue/datatable'
import Column from 'primevue/column'
import Button from 'primevue/button'
import Dialog from 'primevue/dialog'
import InputText from 'primevue/inputtext'
import Textarea from 'primevue/textarea'
import Tag from 'primevue/tag'
import PageHeader from '@/shared/ui/PageHeader.vue'
import AsyncSection from '@/shared/ui/AsyncSection.vue'
import { useCreateWorkspaceMutation, useWorkspacesQuery } from './queries'
import { messageFor } from '@/shared/api/problem'
import { useToast } from 'primevue/usetoast'

const router = useRouter()
const toast = useToast()

const page = ref(1)
const pageSize = ref(25)
const workspaces = useWorkspacesQuery(page.value, pageSize.value)
const createWorkspace = useCreateWorkspaceMutation()

const dialogVisible = ref(false)
const error = ref<string | null>(null)
const form = reactive({ name: '', description: '' })

const items = computed(() => workspaces.data.value?.items ?? [])
const total = computed(() => workspaces.data.value?.total ?? 0)

function severityForStatus(status: string): string {
  return status === 'Active' ? 'success' : status === 'Archived' ? 'warn' : 'danger'
}

function openCreate(): void {
  form.name = ''
  form.description = ''
  error.value = null
  dialogVisible.value = true
}

async function submitCreate(): Promise<void> {
  error.value = null
  try {
    const workspace = await createWorkspace.mutateAsync({
      name: form.name,
      description: form.description || null,
    })
    dialogVisible.value = false
    toast.add({ severity: 'success', summary: 'Workspace created', life: 2500 })
    await router.push({ name: 'workspace', params: { workspaceId: workspace.id } })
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
    <PageHeader title="Workspaces" subtitle="Shared spaces for your team's tasks.">
      <template #actions>
        <Button label="New workspace" icon="pi pi-plus" @click="openCreate" />
      </template>
    </PageHeader>

    <AsyncSection
      :loading="workspaces.isPending.value"
      :error="workspaces.error.value"
      :empty="items.length === 0"
      empty-title="No workspaces yet"
      empty-message="Create a workspace to collaborate with others."
      @retry="workspaces.refetch()"
    >
      <template #empty-action>
        <Button label="New workspace" icon="pi pi-plus" @click="openCreate" />
      </template>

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
        <Column field="name" header="Name">
          <template #body="{ data }">
            <RouterLink :to="{ name: 'workspace', params: { workspaceId: data.id } }">{{
              data.name
            }}</RouterLink>
          </template>
        </Column>
        <Column field="myRole" header="Your role">
          <template #body="{ data }">
            <Tag :value="data.myRole" severity="info" />
          </template>
        </Column>
        <Column field="memberCount" header="Members" />
        <Column field="status" header="Status">
          <template #body="{ data }">
            <Tag :value="data.status" :severity="severityForStatus(data.status)" />
          </template>
        </Column>
        <Column header="Actions">
          <template #body="{ data }">
            <Button
              label="Open"
              icon="pi pi-arrow-right"
              text
              @click="router.push({ name: 'workspace', params: { workspaceId: data.id } })"
            />
          </template>
        </Column>
      </DataTable>
    </AsyncSection>

    <Dialog
      v-model:visible="dialogVisible"
      header="New workspace"
      modal
      :style="{ width: '32rem' }"
    >
      <div class="stack">
        <p v-if="error" class="error">{{ error }}</p>
        <label class="field">
          <span>Name</span>
          <InputText v-model="form.name" maxlength="100" required />
        </label>
        <label class="field">
          <span>Description</span>
          <Textarea v-model="form.description" rows="3" maxlength="1000" />
        </label>
      </div>
      <template #footer>
        <Button label="Cancel" text @click="dialogVisible = false" />
        <Button label="Create" :loading="createWorkspace.isPending.value" @click="submitCreate" />
      </template>
    </Dialog>
  </div>
</template>

<style scoped>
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
