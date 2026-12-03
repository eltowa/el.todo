<script setup lang="ts">
import { computed, reactive, ref } from 'vue'
import { useRoute } from 'vue-router'
import Button from 'primevue/button'
import DataTable from 'primevue/datatable'
import Column from 'primevue/column'
import Dialog from 'primevue/dialog'
import InputText from 'primevue/inputtext'
import ProgressBar from 'primevue/progressbar'
import PageHeader from '@/shared/ui/PageHeader.vue'
import AsyncSection from '@/shared/ui/AsyncSection.vue'
import { messageFor } from '@/shared/api/problem'
import { useToast } from 'primevue/usetoast'
import { formatDate } from '@/shared/i18n'
import { useCreateCycleMutation, useCyclesQuery, useDeleteCycleMutation } from './queries'
import type { Cycle } from '@/shared/api/types'

const route = useRoute()
const toast = useToast()

const workspaceId = String(route.params.workspaceId)
const cycles = useCyclesQuery(workspaceId)
const createCycle = useCreateCycleMutation(workspaceId)
const deleteCycle = useDeleteCycleMutation(workspaceId)

const dialogVisible = ref(false)
const error = ref<string | null>(null)
const form = reactive({ name: '', startsOn: '', endsOn: '' })

const items = computed(() => cycles.data.value ?? [])

function progress(cycle: Cycle): number {
  return cycle.todoCount === 0 ? 0 : Math.round((cycle.completedCount / cycle.todoCount) * 100)
}

function openCreate(): void {
  form.name = ''
  form.startsOn = ''
  form.endsOn = ''
  error.value = null
  dialogVisible.value = true
}

async function submitCreate(): Promise<void> {
  error.value = null
  try {
    await createCycle.mutateAsync({ name: form.name, startsOn: form.startsOn, endsOn: form.endsOn })
    dialogVisible.value = false
    toast.add({ severity: 'success', summary: 'Cycle created', life: 2500 })
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function remove(cycleId: string): Promise<void> {
  try {
    await deleteCycle.mutateAsync(cycleId)
    toast.add({ severity: 'success', summary: 'Cycle removed', life: 2000 })
  } catch (caught) {
    toast.add({ severity: 'error', summary: messageFor(caught), life: 4000 })
  }
}
</script>

<template>
  <div class="page">
    <PageHeader title="Cycles" subtitle="Time-boxed sprints for the workspace.">
      <template #actions>
        <Button label="New cycle" icon="pi pi-plus" @click="openCreate" />
      </template>
    </PageHeader>

    <AsyncSection
      :loading="cycles.isPending.value"
      :error="cycles.error.value"
      :empty="items.length === 0"
      empty-title="No cycles yet"
      empty-message="Create a cycle to plan a time-boxed sprint."
      @retry="cycles.refetch()"
    >
      <template #empty-action>
        <Button label="New cycle" icon="pi pi-plus" @click="openCreate" />
      </template>

      <DataTable :value="items" data-key="id">
        <Column field="name" header="Cycle" />
        <Column field="startsOn" header="Starts">
          <template #body="{ data }">{{ formatDate(data.startsOn) }}</template>
        </Column>
        <Column field="endsOn" header="Ends">
          <template #body="{ data }">{{ formatDate(data.endsOn) }}</template>
        </Column>
        <Column header="Progress">
          <template #body="{ data }">
            <div class="progress">
              <ProgressBar :value="progress(data)" :show-value="false" style="height: 0.5rem" />
              <span class="muted">{{ data.completedCount }}/{{ data.todoCount }}</span>
            </div>
          </template>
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

    <Dialog v-model:visible="dialogVisible" header="New cycle" modal :style="{ width: '30rem' }">
      <div class="stack">
        <p v-if="error" class="error">{{ error }}</p>
        <label class="field"
          ><span>Name</span><InputText v-model="form.name" maxlength="80" required
        /></label>
        <label class="field"
          ><span>Starts on</span><InputText v-model="form.startsOn" type="date" required
        /></label>
        <label class="field"
          ><span>Ends on</span><InputText v-model="form.endsOn" type="date" required
        /></label>
      </div>
      <template #footer>
        <Button label="Cancel" text @click="dialogVisible = false" />
        <Button label="Create" :loading="createCycle.isPending.value" @click="submitCreate" />
      </template>
    </Dialog>
  </div>
</template>

<style scoped>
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
