<script setup lang="ts">
import { computed, reactive, ref } from 'vue'
import DataTable from 'primevue/datatable'
import Column from 'primevue/column'
import Button from 'primevue/button'
import Dialog from 'primevue/dialog'
import InputText from 'primevue/inputtext'
import Textarea from 'primevue/textarea'
import Select from 'primevue/select'
import MultiSelect from 'primevue/multiselect'
import DatePicker from 'primevue/datepicker'
import ToggleSwitch from 'primevue/toggleswitch'
import Tag from 'primevue/tag'
import PageHeader from '@/shared/ui/PageHeader.vue'
import AsyncSection from '@/shared/ui/AsyncSection.vue'
import {
  useCompleteTodoMutation,
  useCreateTodoMutation,
  useDeleteTodoMutation,
  useReopenTodoMutation,
  useTodosQuery,
  type TodoFilters,
} from './queries'
import { messageFor } from '@/shared/api/problem'
import { useToast } from 'primevue/usetoast'
import type { Todo, TodoPriority, TodoStatus } from '@/shared/api/types'
import { formatDate } from '@/shared/i18n'

const toast = useToast()

const filters = reactive<TodoFilters>({
  scope: 'all',
  state: 'active',
  status: [],
  priority: [],
  assignedToMe: false,
  q: '',
  sort: 'dueAt',
  direction: 'asc',
  page: 1,
  pageSize: 25,
})

const statusOptions: TodoStatus[] = ['Pending', 'InProgress', 'Completed']
const priorityOptions: TodoPriority[] = ['Low', 'Medium', 'High', 'Urgent']
const scopeOptions = [
  { label: 'All my todos', value: 'all' },
  { label: 'Personal only', value: 'personal' },
  { label: 'Workspace', value: 'workspace' },
]
const stateOptions = [
  { label: 'Active', value: 'active' },
  { label: 'Archived', value: 'archived' },
  { label: 'Deleted', value: 'deleted' },
]

const todos = useTodosQuery(filters)
const createTodo = useCreateTodoMutation()
const completeTodo = useCompleteTodoMutation()
const reopenTodo = useReopenTodoMutation()
const deleteTodo = useDeleteTodoMutation()

const dialogVisible = ref(false)
const error = ref<string | null>(null)
const form = reactive<{
  title: string
  description: string
  priority: TodoPriority
  dueAt: Date | null
}>({
  title: '',
  description: '',
  priority: 'Medium',
  dueAt: null,
})

const items = computed(() => todos.data.value?.items ?? [])
const total = computed(() => todos.data.value?.total ?? 0)

function severityForPriority(priority: TodoPriority): string {
  return priority === 'Urgent'
    ? 'danger'
    : priority === 'High'
      ? 'warn'
      : priority === 'Low'
        ? 'secondary'
        : 'info'
}

function openCreate(): void {
  form.title = ''
  form.description = ''
  form.priority = 'Medium'
  form.dueAt = null
  error.value = null
  dialogVisible.value = true
}

async function submitCreate(): Promise<void> {
  error.value = null
  try {
    await createTodo.mutateAsync({
      title: form.title,
      description: form.description || null,
      priority: form.priority,
      dueAt: form.dueAt ? form.dueAt.toISOString() : null,
      workspaceId: filters.scope === 'workspace' ? (filters.workspaceId ?? null) : null,
    })
    dialogVisible.value = false
    toast.add({ severity: 'success', summary: 'Todo created', life: 2500 })
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function toggleComplete(todo: Todo): Promise<void> {
  try {
    if (todo.status === 'Completed') {
      await reopenTodo.mutateAsync(todo.id)
    } else {
      await completeTodo.mutateAsync(todo.id)
    }
  } catch (caught) {
    toast.add({ severity: 'error', summary: messageFor(caught), life: 3500 })
  }
}

async function remove(todo: Todo): Promise<void> {
  try {
    await deleteTodo.mutateAsync(todo.id)
    toast.add({ severity: 'success', summary: 'Todo deleted', life: 2500 })
  } catch (caught) {
    toast.add({ severity: 'error', summary: messageFor(caught), life: 3500 })
  }
}

function applyFilters(): void {
  filters.page = 1
}

function onPage(event: { page: number; rows: number }): void {
  filters.page = event.page + 1
  filters.pageSize = event.rows
}
</script>

<template>
  <div class="page">
    <PageHeader title="My todos" subtitle="Create, filter and work through your tasks.">
      <template #actions>
        <Button label="New todo" icon="pi pi-plus" @click="openCreate" />
      </template>
    </PageHeader>

    <div class="filters card">
      <InputText
        v-model="filters.q"
        placeholder="Search…"
        aria-label="Search todos"
        @keyup.enter="applyFilters"
      />
      <Select
        v-model="filters.scope"
        :options="scopeOptions"
        option-label="label"
        option-value="value"
        aria-label="Scope"
        @change="applyFilters"
      />
      <Select
        v-model="filters.state"
        :options="stateOptions"
        option-label="label"
        option-value="value"
        aria-label="State"
        @change="applyFilters"
      />
      <MultiSelect
        v-model="filters.status"
        :options="statusOptions"
        placeholder="Status"
        aria-label="Status"
        @change="applyFilters"
      />
      <MultiSelect
        v-model="filters.priority"
        :options="priorityOptions"
        placeholder="Priority"
        aria-label="Priority"
        @change="applyFilters"
      />
      <label class="filters__toggle">
        <ToggleSwitch v-model="filters.assignedToMe" aria-label="Assigned to me" />
        <span>Assigned to me</span>
      </label>
    </div>

    <AsyncSection
      :loading="todos.isPending.value"
      :error="todos.error.value"
      :empty="items.length === 0"
      empty-title="No todos yet"
      empty-message="Create your first todo to get started."
      @retry="todos.refetch()"
    >
      <template #empty-action>
        <Button label="New todo" icon="pi pi-plus" @click="openCreate" />
      </template>

      <DataTable
        :value="items"
        :total-records="total"
        :rows="filters.pageSize"
        :first="(filters.page - 1) * filters.pageSize"
        lazy
        paginator
        data-key="id"
        @page="onPage"
      >
        <Column field="title" header="Title" sortable>
          <template #body="{ data }">
            <RouterLink :to="{ name: 'todo-detail', params: { id: data.id } }">{{
              data.title
            }}</RouterLink>
          </template>
        </Column>
        <Column field="status" header="Status">
          <template #body="{ data }">
            <Tag
              :value="data.status"
              :severity="data.status === 'Completed' ? 'success' : 'secondary'"
            />
          </template>
        </Column>
        <Column field="priority" header="Priority">
          <template #body="{ data }">
            <Tag :value="data.priority" :severity="severityForPriority(data.priority)" />
          </template>
        </Column>
        <Column field="dueAt" header="Due">
          <template #body="{ data }">
            <span
              :class="{
                'is-overdue':
                  data.status !== 'Completed' && data.dueAt && new Date(data.dueAt) < new Date(),
              }"
            >
              {{ data.dueAt ? formatDate(data.dueAt) : '—' }}
            </span>
          </template>
        </Column>
        <Column header="Actions">
          <template #body="{ data }">
            <div class="row">
              <Button
                :icon="data.status === 'Completed' ? 'pi pi-undo' : 'pi pi-check'"
                text
                rounded
                :aria-label="data.status === 'Completed' ? 'Reopen todo' : 'Complete todo'"
                @click="toggleComplete(data)"
              />
              <Button
                icon="pi pi-trash"
                text
                rounded
                severity="danger"
                aria-label="Delete todo"
                @click="remove(data)"
              />
            </div>
          </template>
        </Column>
      </DataTable>
    </AsyncSection>

    <Dialog v-model:visible="dialogVisible" header="New todo" modal :style="{ width: '32rem' }">
      <div class="stack">
        <p v-if="error" class="error">{{ error }}</p>
        <label class="field">
          <span>Title</span>
          <InputText v-model="form.title" maxlength="200" required />
        </label>
        <label class="field">
          <span>Description</span>
          <Textarea v-model="form.description" rows="3" maxlength="10000" />
        </label>
        <label class="field">
          <span>Priority</span>
          <Select v-model="form.priority" :options="priorityOptions" />
        </label>
        <label class="field">
          <span>Due date</span>
          <DatePicker v-model="form.dueAt" show-time />
        </label>
      </div>
      <template #footer>
        <Button label="Cancel" text @click="dialogVisible = false" />
        <Button label="Create" :loading="createTodo.isPending.value" @click="submitCreate" />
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

.filters__toggle {
  display: flex;
  align-items: center;
  gap: var(--space-2);
  font-size: var(--font-size-sm);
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

.is-overdue {
  color: var(--color-danger);
  font-weight: var(--font-weight-medium);
}
</style>
