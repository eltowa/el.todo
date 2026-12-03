<script setup lang="ts">
import { computed, reactive, ref } from 'vue'
import { useRoute } from 'vue-router'
import Button from 'primevue/button'
import DataTable from 'primevue/datatable'
import Column from 'primevue/column'
import Dialog from 'primevue/dialog'
import InputText from 'primevue/inputtext'
import Textarea from 'primevue/textarea'
import Select from 'primevue/select'
import Tag from 'primevue/tag'
import PageHeader from '@/shared/ui/PageHeader.vue'
import AsyncSection from '@/shared/ui/AsyncSection.vue'
import { messageFor } from '@/shared/api/problem'
import { useToast } from 'primevue/usetoast'
import { formatDate } from '@/shared/i18n'
import {
  useCreateMilestoneMutation,
  useDeleteMilestoneMutation,
  useMilestonesQuery,
  useProjectQuery,
} from './queries'
import type { MilestoneStatus } from '@/shared/api/types'

const route = useRoute()
const toast = useToast()

const workspaceId = String(route.params.workspaceId)
const projectId = String(route.params.projectId)

const project = useProjectQuery(workspaceId, projectId)
const milestones = useMilestonesQuery(workspaceId, projectId)
const createMilestone = useCreateMilestoneMutation(workspaceId, projectId)
const deleteMilestone = useDeleteMilestoneMutation(workspaceId, projectId)

const dialogVisible = ref(false)
const error = ref<string | null>(null)
const form = reactive({
  name: '',
  description: '',
  targetDate: '',
  status: 'Upcoming' as MilestoneStatus,
})

const statusOptions = ['Upcoming', 'InProgress', 'Completed'].map((value) => ({
  label: value,
  value,
}))
const items = computed(() => milestones.data.value ?? [])

function severityForStatus(value: string): string {
  return value === 'Completed' ? 'success' : value === 'InProgress' ? 'info' : 'warn'
}

function openCreate(): void {
  form.name = ''
  form.description = ''
  form.targetDate = ''
  form.status = 'Upcoming'
  error.value = null
  dialogVisible.value = true
}

async function submitCreate(): Promise<void> {
  error.value = null
  try {
    await createMilestone.mutateAsync({
      name: form.name,
      description: form.description || null,
      targetDate: form.targetDate || null,
      status: form.status,
    })
    dialogVisible.value = false
    toast.add({ severity: 'success', summary: 'Milestone added', life: 2500 })
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function remove(milestoneId: string): Promise<void> {
  try {
    await deleteMilestone.mutateAsync(milestoneId)
    toast.add({ severity: 'success', summary: 'Milestone removed', life: 2000 })
  } catch (caught) {
    toast.add({ severity: 'error', summary: messageFor(caught), life: 4000 })
  }
}
</script>

<template>
  <div class="page">
    <PageHeader :title="project.data.value?.name ?? 'Project'" subtitle="Milestones and progress.">
      <template #actions>
        <Button label="Add milestone" icon="pi pi-plus" @click="openCreate" />
      </template>
    </PageHeader>

    <AsyncSection
      :loading="project.isPending.value"
      :error="project.error.value"
      @retry="project.refetch()"
    >
      <div class="card summary">
        <div class="summary__row">
          <span class="muted">Status</span><Tag :value="project.data.value?.status ?? ''" />
        </div>
        <div class="summary__row">
          <span class="muted">Target</span
          ><span>{{
            project.data.value?.targetDate ? formatDate(project.data.value.targetDate) : '—'
          }}</span>
        </div>
        <div class="summary__row">
          <span class="muted">Progress</span
          ><span>{{ project.data.value?.completedCount }}/{{ project.data.value?.todoCount }}</span>
        </div>
        <p v-if="project.data.value?.description" class="muted">
          {{ project.data.value.description }}
        </p>
      </div>
    </AsyncSection>

    <AsyncSection
      :loading="milestones.isPending.value"
      :error="milestones.error.value"
      :empty="items.length === 0"
      empty-title="No milestones yet"
      empty-message="Add a milestone to mark a checkpoint."
      @retry="milestones.refetch()"
    >
      <DataTable :value="items" data-key="id">
        <Column field="name" header="Milestone" />
        <Column field="status" header="Status">
          <template #body="{ data }"
            ><Tag :value="data.status" :severity="severityForStatus(data.status)"
          /></template>
        </Column>
        <Column field="targetDate" header="Target">
          <template #body="{ data }">{{
            data.targetDate ? formatDate(data.targetDate) : '—'
          }}</template>
        </Column>
        <Column header="Actions">
          <template #body="{ data }">
            <Button
              label="Remove"
              icon="pi pi-trash"
              text
              severity="danger"
              @click="remove(data.id)"
            />
          </template>
        </Column>
      </DataTable>
    </AsyncSection>

    <Dialog
      v-model:visible="dialogVisible"
      header="Add milestone"
      modal
      :style="{ width: '32rem' }"
    >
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
        <Button label="Add" :loading="createMilestone.isPending.value" @click="submitCreate" />
      </template>
    </Dialog>
  </div>
</template>

<style scoped>
.summary {
  display: flex;
  flex-direction: column;
  gap: var(--space-3);
  padding: var(--space-5);
}

.summary__row {
  display: flex;
  justify-content: space-between;
  gap: var(--space-4);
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
