<script setup lang="ts">
import { computed, ref } from 'vue'
import DataTable from 'primevue/datatable'
import Column from 'primevue/column'
import Button from 'primevue/button'
import Tag from 'primevue/tag'
import PageHeader from '@/shared/ui/PageHeader.vue'
import AsyncSection from '@/shared/ui/AsyncSection.vue'
import { useAssignedTodosQuery, useCompleteTodoMutation, useReopenTodoMutation } from './queries'
import { messageFor } from '@/shared/api/problem'
import { useToast } from 'primevue/usetoast'
import type { Todo } from '@/shared/api/types'
import { formatDate } from '@/shared/i18n'

const toast = useToast()
const page = ref(1)
const pageSize = ref(25)
const assigned = useAssignedTodosQuery(page.value, pageSize.value)
const completeTodo = useCompleteTodoMutation()
const reopenTodo = useReopenTodoMutation()

const items = computed(() => assigned.data.value?.items ?? [])
const total = computed(() => assigned.data.value?.total ?? 0)

function severityForPriority(priority: string): string {
  return priority === 'Urgent'
    ? 'danger'
    : priority === 'High'
      ? 'warn'
      : priority === 'Low'
        ? 'secondary'
        : 'info'
}

async function toggle(todo: Todo): Promise<void> {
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

function onPage(event: { page: number; rows: number }): void {
  page.value = event.page + 1
  pageSize.value = event.rows
}
</script>

<template>
  <div class="page">
    <PageHeader title="Assigned to me" subtitle="Workspace todos assigned to you." />

    <AsyncSection
      :loading="assigned.isPending.value"
      :error="assigned.error.value"
      :empty="items.length === 0"
      empty-title="Nothing assigned"
      empty-message="Workspace todos assigned to you appear here."
      @retry="assigned.refetch()"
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
        <Column field="title" header="Title">
          <template #body="{ data }">
            <RouterLink :to="{ name: 'todo-detail', params: { id: data.id } }">{{
              data.title
            }}</RouterLink>
          </template>
        </Column>
        <Column field="status" header="Status">
          <template #body="{ data }"><Tag :value="data.status" /></template>
        </Column>
        <Column field="priority" header="Priority">
          <template #body="{ data }"
            ><Tag :value="data.priority" :severity="severityForPriority(data.priority)"
          /></template>
        </Column>
        <Column field="dueAt" header="Due">
          <template #body="{ data }">{{ data.dueAt ? formatDate(data.dueAt) : '—' }}</template>
        </Column>
        <Column header="Actions">
          <template #body="{ data }">
            <Button
              :icon="data.status === 'Completed' ? 'pi pi-undo' : 'pi pi-check'"
              text
              rounded
              :aria-label="data.status === 'Completed' ? 'Reopen' : 'Complete'"
              @click="toggle(data)"
            />
          </template>
        </Column>
      </DataTable>
    </AsyncSection>
  </div>
</template>
