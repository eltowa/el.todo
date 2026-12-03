<script setup lang="ts">
import { computed, reactive, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import Button from 'primevue/button'
import DataTable from 'primevue/datatable'
import Column from 'primevue/column'
import Dialog from 'primevue/dialog'
import InputText from 'primevue/inputtext'
import Textarea from 'primevue/textarea'
import Select from 'primevue/select'
import ProgressBar from 'primevue/progressbar'
import Tag from 'primevue/tag'
import PageHeader from '@/shared/ui/PageHeader.vue'
import AsyncSection from '@/shared/ui/AsyncSection.vue'
import { messageFor } from '@/shared/api/problem'
import { useToast } from 'primevue/usetoast'
import { formatDate } from '@/shared/i18n'
import { useCreateProjectMutation, useProjectsQuery } from './queries'
import type { Project, ProjectStatus } from '@/shared/api/types'

const route = useRoute()
const router = useRouter()
const toast = useToast()

const workspaceId = String(route.params.workspaceId)
const status = ref('')
const projects = useProjectsQuery(workspaceId, status.value)
const createProject = useCreateProjectMutation(workspaceId)

const dialogVisible = ref(false)
const error = ref<string | null>(null)
const form = reactive({
  name: '',
  description: '',
  status: 'Planned' as ProjectStatus,
  targetDate: '',
})

const statusOptions = ['Planned', 'Started', 'Paused', 'Completed', 'Cancelled'].map((value) => ({
  label: value,
  value,
}))
const filterOptions = [{ label: 'Any status', value: '' }, ...statusOptions]

const items = computed(() => projects.data.value?.items ?? [])

function severityForStatus(value: string): string {
  return value === 'Completed'
    ? 'success'
    : value === 'Cancelled'
      ? 'danger'
      : value === 'Paused'
        ? 'warn'
        : 'info'
}

function progress(project: Project): number {
  return project.todoCount === 0
    ? 0
    : Math.round((project.completedCount / project.todoCount) * 100)
}

function openCreate(): void {
  form.name = ''
  form.description = ''
  form.status = 'Planned'
  form.targetDate = ''
  error.value = null
  dialogVisible.value = true
}

async function submitCreate(): Promise<void> {
  error.value = null
  try {
    await createProject.mutateAsync({
      name: form.name,
      description: form.description || null,
      status: form.status,
      targetDate: form.targetDate || null,
    })
    dialogVisible.value = false
    toast.add({ severity: 'success', summary: 'Project created', life: 2500 })
  } catch (caught) {
    error.value = messageFor(caught)
  }
}
</script>

<template>
  <div class="page">
    <PageHeader
      title="Projects"
      subtitle="Group work into deliverables with milestones and target dates."
    >
      <template #actions>
        <Button label="New project" icon="pi pi-plus" @click="openCreate" />
      </template>
    </PageHeader>

    <div class="filters card">
      <Select
        v-model="status"
        :options="filterOptions"
        option-label="label"
        option-value="value"
        aria-label="Status"
        @change="projects.refetch()"
      />
    </div>

    <AsyncSection
      :loading="projects.isPending.value"
      :error="projects.error.value"
      :empty="items.length === 0"
      empty-title="No projects yet"
      empty-message="Create a project to start grouping todos."
      @retry="projects.refetch()"
    >
      <template #empty-action>
        <Button label="New project" icon="pi pi-plus" @click="openCreate" />
      </template>

      <DataTable :value="items" data-key="id">
        <Column field="name" header="Project">
          <template #body="{ data }">
            <RouterLink :to="{ name: 'project', params: { workspaceId, projectId: data.id } }">{{
              data.name
            }}</RouterLink>
          </template>
        </Column>
        <Column field="status" header="Status">
          <template #body="{ data }"
            ><Tag :value="data.status" :severity="severityForStatus(data.status)"
          /></template>
        </Column>
        <Column header="Progress">
          <template #body="{ data }">
            <div class="progress">
              <ProgressBar :value="progress(data)" :show-value="false" style="height: 0.5rem" />
              <span class="muted">{{ data.completedCount }}/{{ data.todoCount }}</span>
            </div>
          </template>
        </Column>
        <Column field="targetDate" header="Target">
          <template #body="{ data }">{{
            data.targetDate ? formatDate(data.targetDate) : '—'
          }}</template>
        </Column>
        <Column header="Actions">
          <template #body="{ data }">
            <Button
              label="Open"
              icon="pi pi-arrow-right"
              text
              @click="router.push({ name: 'project', params: { workspaceId, projectId: data.id } })"
            />
          </template>
        </Column>
      </DataTable>
    </AsyncSection>

    <Dialog v-model:visible="dialogVisible" header="New project" modal :style="{ width: '32rem' }">
      <div class="stack">
        <p v-if="error" class="error">{{ error }}</p>
        <label class="field"
          ><span>Name</span><InputText v-model="form.name" maxlength="120" required
        /></label>
        <label class="field"
          ><span>Description</span><Textarea v-model="form.description" rows="3" maxlength="2000"
        /></label>
        <label class="field">
          <span>Status</span>
          <Select
            v-model="form.status"
            :options="statusOptions"
            option-label="label"
            option-value="value"
          />
        </label>
        <label class="field"
          ><span>Target date</span><InputText v-model="form.targetDate" type="date"
        /></label>
      </div>
      <template #footer>
        <Button label="Cancel" text @click="dialogVisible = false" />
        <Button label="Create" :loading="createProject.isPending.value" @click="submitCreate" />
      </template>
    </Dialog>
  </div>
</template>

<style scoped>
.filters {
  display: flex;
  gap: var(--space-4);
  padding: var(--space-4);
}

.progress {
  display: flex;
  align-items: center;
  gap: var(--space-3);
  min-width: 10rem;
}

.progress :deep(.p-progressbar) {
  flex: 1;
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
