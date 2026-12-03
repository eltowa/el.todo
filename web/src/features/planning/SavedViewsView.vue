<script setup lang="ts">
import { computed, reactive, ref } from 'vue'
import Button from 'primevue/button'
import DataTable from 'primevue/datatable'
import Column from 'primevue/column'
import Dialog from 'primevue/dialog'
import InputText from 'primevue/inputtext'
import Select from 'primevue/select'
import PageHeader from '@/shared/ui/PageHeader.vue'
import AsyncSection from '@/shared/ui/AsyncSection.vue'
import { messageFor } from '@/shared/api/problem'
import { useToast } from 'primevue/usetoast'
import { formatDateTime } from '@/shared/i18n'
import {
  useCreateSavedViewMutation,
  useDeleteSavedViewMutation,
  useFavoritesQuery,
  useSavedViewsQuery,
} from './queries'

const toast = useToast()

const views = useSavedViewsQuery()
const favorites = useFavoritesQuery()
const createView = useCreateSavedViewMutation()
const deleteView = useDeleteSavedViewMutation()

const dialogVisible = ref(false)
const error = ref<string | null>(null)
const form = reactive({ name: '', status: '', priority: '' })

const statusOptions = [
  { label: 'Any status', value: '' },
  { label: 'Pending', value: 'Pending' },
  { label: 'In progress', value: 'InProgress' },
  { label: 'Completed', value: 'Completed' },
]
const priorityOptions = [
  { label: 'Any priority', value: '' },
  { label: 'Low', value: 'Low' },
  { label: 'Medium', value: 'Medium' },
  { label: 'High', value: 'High' },
  { label: 'Urgent', value: 'Urgent' },
]

const items = computed(() => views.data.value ?? [])
const favoriteItems = computed(() => favorites.data.value ?? [])

function openCreate(): void {
  form.name = ''
  form.status = ''
  form.priority = ''
  error.value = null
  dialogVisible.value = true
}

async function submit(): Promise<void> {
  error.value = null
  try {
    const filter: Record<string, string> = {}
    if (form.status) filter.status = form.status
    if (form.priority) filter.priority = form.priority
    await createView.mutateAsync({ name: form.name, filter })
    dialogVisible.value = false
    toast.add({ severity: 'success', summary: 'View saved', life: 2000 })
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function remove(id: string): Promise<void> {
  try {
    await deleteView.mutateAsync(id)
    toast.add({ severity: 'success', summary: 'View removed', life: 2000 })
  } catch (caught) {
    toast.add({ severity: 'error', summary: messageFor(caught), life: 4000 })
  }
}
</script>

<template>
  <div class="page">
    <PageHeader title="Saved views & favorites" subtitle="Reusable filters and starred items.">
      <template #actions>
        <Button label="New view" icon="pi pi-plus" @click="openCreate" />
      </template>
    </PageHeader>

    <section class="card section">
      <h2 class="section__title">Saved views</h2>
      <AsyncSection
        :loading="views.isPending.value"
        :error="views.error.value"
        :empty="items.length === 0"
        empty-title="No saved views"
        @retry="views.refetch()"
      >
        <DataTable :value="items" data-key="id">
          <Column field="name" header="Name" />
          <Column field="createdAt" header="Created">
            <template #body="{ data }">{{ formatDateTime(data.createdAt) }}</template>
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
    </section>

    <section class="card section">
      <h2 class="section__title">Favorites</h2>
      <AsyncSection
        :loading="favorites.isPending.value"
        :error="favorites.error.value"
        :empty="favoriteItems.length === 0"
        empty-title="Nothing starred yet"
        @retry="favorites.refetch()"
      >
        <DataTable :value="favoriteItems" data-key="id">
          <Column field="entityType" header="Type" />
          <Column field="entityId" header="Entity" />
          <Column field="createdAt" header="Added">
            <template #body="{ data }">{{ formatDateTime(data.createdAt) }}</template>
          </Column>
        </DataTable>
      </AsyncSection>
    </section>

    <Dialog
      v-model:visible="dialogVisible"
      header="New saved view"
      modal
      :style="{ width: '30rem' }"
    >
      <div class="stack">
        <p v-if="error" class="error">{{ error }}</p>
        <label class="field"
          ><span>Name</span><InputText v-model="form.name" maxlength="100" required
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
        <label class="field">
          <span>Priority</span>
          <Select
            v-model="form.priority"
            :options="priorityOptions"
            option-label="label"
            option-value="value"
          />
        </label>
      </div>
      <template #footer>
        <Button label="Cancel" text @click="dialogVisible = false" />
        <Button label="Save" :loading="createView.isPending.value" @click="submit" />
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
