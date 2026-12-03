<script setup lang="ts">
import { computed, reactive, ref } from 'vue'
import DataTable from 'primevue/datatable'
import Column from 'primevue/column'
import Button from 'primevue/button'
import Dialog from 'primevue/dialog'
import InputText from 'primevue/inputtext'
import ColorPicker from 'primevue/colorpicker'
import Message from 'primevue/message'
import AsyncSection from '@/shared/ui/AsyncSection.vue'
import { messageFor } from '@/shared/api/problem'
import { useToast } from 'primevue/usetoast'
import {
  useCreateOrganizationItemMutation,
  useDeleteOrganizationItemMutation,
  useOrganizationListQuery,
  useUpdateOrganizationItemMutation,
  type OrganizationKind,
} from './queries'
import type { OrganizationItem } from '@/shared/api/types'

const props = defineProps<{
  kind: OrganizationKind
  workspaceId: string | null
  canManage: boolean
}>()
const toast = useToast()

const list = useOrganizationListQuery(props.kind, props.workspaceId)
const createItem = useCreateOrganizationItemMutation(props.kind)
const updateItem = useUpdateOrganizationItemMutation(props.kind)
const deleteItem = useDeleteOrganizationItemMutation(props.kind)

const dialogVisible = ref(false)
const editing = ref<OrganizationItem | null>(null)
const error = ref<string | null>(null)
const form = reactive<{ name: string; color: string }>({ name: '', color: '' })

const title = computed(() => (props.kind === 'categories' ? 'Categories' : 'Tags'))
const items = computed(() => list.data.value?.items ?? [])

function openCreate(): void {
  editing.value = null
  form.name = ''
  form.color = ''
  error.value = null
  dialogVisible.value = true
}

function openEdit(item: OrganizationItem): void {
  editing.value = item
  form.name = item.name
  form.color = item.color ?? ''
  error.value = null
  dialogVisible.value = true
}

async function submit(): Promise<void> {
  error.value = null
  const color = form.color ? (form.color.startsWith('#') ? form.color : `#${form.color}`) : null
  try {
    if (editing.value) {
      await updateItem.mutateAsync({
        id: editing.value.id,
        ifMatch: `W/"${editing.value.version}"`,
        name: form.name,
        color,
      })
      toast.add({ severity: 'success', summary: 'Saved', life: 2000 })
    } else {
      await createItem.mutateAsync({ name: form.name, workspaceId: props.workspaceId, color })
      toast.add({ severity: 'success', summary: 'Created', life: 2000 })
    }
    dialogVisible.value = false
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function remove(item: OrganizationItem): Promise<void> {
  try {
    await deleteItem.mutateAsync(item.id)
    toast.add({ severity: 'success', summary: 'Deleted', life: 2000 })
  } catch (caught) {
    toast.add({ severity: 'error', summary: messageFor(caught), life: 3500 })
  }
}
</script>

<template>
  <section class="card panel">
    <header class="panel__header">
      <h2>{{ title }}</h2>
      <Button
        label="New"
        icon="pi pi-plus"
        size="small"
        :disabled="!canManage"
        @click="openCreate"
      />
    </header>

    <AsyncSection
      :loading="list.isPending.value"
      :error="list.error.value"
      :empty="items.length === 0"
      :empty-title="`No ${title.toLowerCase()} yet`"
      @retry="list.refetch()"
    >
      <DataTable :value="items" data-key="id" size="small">
        <Column field="name" header="Name">
          <template #body="{ data }">
            <span class="chip">
              <span
                v-if="data.color"
                class="chip__swatch"
                :style="{ backgroundColor: data.color }"
                aria-hidden="true"
              />
              {{ data.name }}
            </span>
          </template>
        </Column>
        <Column field="scope" header="Scope">
          <template #body="{ data }">{{ data.scope }}</template>
        </Column>
        <Column header="Actions">
          <template #body="{ data }">
            <div class="row">
              <Button
                icon="pi pi-pencil"
                text
                rounded
                aria-label="Edit"
                :disabled="!canManage"
                @click="openEdit(data)"
              />
              <Button
                icon="pi pi-trash"
                text
                rounded
                severity="danger"
                aria-label="Delete"
                :disabled="!canManage"
                @click="remove(data)"
              />
            </div>
          </template>
        </Column>
      </DataTable>
    </AsyncSection>

    <Dialog
      v-model:visible="dialogVisible"
      :header="editing ? `Edit ${title.slice(0, -1)}` : `New ${title.slice(0, -1)}`"
      modal
      :style="{ width: '26rem' }"
    >
      <div class="stack">
        <Message v-if="error" severity="error" :closable="false">{{ error }}</Message>
        <label class="field">
          <span>Name</span>
          <InputText v-model="form.name" maxlength="50" required />
        </label>
        <label class="field">
          <span>Colour (optional)</span>
          <ColorPicker v-model="form.color" format="hex" />
        </label>
      </div>
      <template #footer>
        <Button label="Cancel" text @click="dialogVisible = false" />
        <Button
          label="Save"
          :loading="createItem.isPending.value || updateItem.isPending.value"
          @click="submit"
        />
      </template>
    </Dialog>
  </section>
</template>

<style scoped>
.panel {
  padding: var(--space-5);
  display: flex;
  flex-direction: column;
  gap: var(--space-4);
}

.panel__header {
  display: flex;
  align-items: center;
  justify-content: space-between;
}

.chip {
  display: inline-flex;
  align-items: center;
  gap: var(--space-2);
}

.chip__swatch {
  width: 12px;
  height: 12px;
  border-radius: var(--radius-full);
  border: 1px solid var(--color-border);
}

.field {
  display: flex;
  flex-direction: column;
  gap: var(--space-2);
  font-size: var(--font-size-sm);
  font-weight: var(--font-weight-medium);
}
</style>
