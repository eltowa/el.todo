<script setup lang="ts">
import { computed, ref } from 'vue'
import Select from 'primevue/select'
import Button from 'primevue/button'
import DataTable from 'primevue/datatable'
import Column from 'primevue/column'
import PageHeader from '@/shared/ui/PageHeader.vue'
import AsyncSection from '@/shared/ui/AsyncSection.vue'
import { useDashboardQuery, useTrendsQuery, downloadTodosCsv } from '@/features/reporting/queries'
import { useSessionStore } from '@/shared/auth/session'
import { messageFor } from '@/shared/api/problem'
import { useToast } from 'primevue/usetoast'

const session = useSessionStore()
const toast = useToast()
const scope = ref<'personal' | 'all'>('personal')

const dashboard = useDashboardQuery(scope.value)
const today = new Date()
const from = new Date(today.getTime() - 29 * 24 * 60 * 60 * 1000).toISOString().slice(0, 10)
const to = today.toISOString().slice(0, 10)
const trends = useTrendsQuery(from, to, 'day', scope.value)

const scopeOptions = [
  { label: 'Personal', value: 'personal' },
  { label: 'Personal + assigned', value: 'all' },
]

const totals = computed(() => dashboard.data.value?.totals)
const points = computed(() => trends.data.value?.points ?? [])

async function exportCsv(): Promise<void> {
  try {
    const blob = await downloadTodosCsv()
    const url = URL.createObjectURL(blob)
    const anchor = document.createElement('a')
    anchor.href = url
    anchor.download = 'todos.csv'
    anchor.click()
    URL.revokeObjectURL(url)
  } catch (caught) {
    toast.add({ severity: 'error', summary: messageFor(caught), life: 3500 })
  }
}

function reload(): void {
  dashboard.refetch()
  trends.refetch()
}
</script>

<template>
  <div class="page">
    <PageHeader
      :title="`Welcome, ${session.displayName || 'there'}`"
      subtitle="Your productivity at a glance."
    >
      <template #actions>
        <Select
          v-model="scope"
          :options="scopeOptions"
          option-label="label"
          option-value="value"
          aria-label="Scope"
          @change="reload"
        />
        <Button label="Export CSV" icon="pi pi-download" text @click="exportCsv" />
      </template>
    </PageHeader>

    <AsyncSection
      :loading="dashboard.isPending.value"
      :error="dashboard.error.value"
      @retry="reload"
    >
      <div class="stats">
        <div class="stat card">
          <span class="stat__label">Total</span>
          <span class="stat__value">{{ totals?.total ?? 0 }}</span>
        </div>
        <div class="stat card">
          <span class="stat__label">Completed</span>
          <span class="stat__value">{{ totals?.completed ?? 0 }}</span>
        </div>
        <div class="stat card">
          <span class="stat__label">Pending</span>
          <span class="stat__value">{{ totals?.pending ?? 0 }}</span>
        </div>
        <div class="stat card">
          <span class="stat__label">Overdue</span>
          <span class="stat__value stat__value--danger">{{ totals?.overdue ?? 0 }}</span>
        </div>
        <div class="stat card">
          <span class="stat__label">Due today</span>
          <span class="stat__value">{{ dashboard.data.value?.dueToday ?? 0 }}</span>
        </div>
        <div class="stat card">
          <span class="stat__label">Completed this week</span>
          <span class="stat__value">{{ dashboard.data.value?.completedThisWeek ?? 0 }}</span>
        </div>
      </div>
    </AsyncSection>

    <section class="card">
      <h2 class="section-title">Last 30 days</h2>
      <AsyncSection
        :loading="trends.isPending.value"
        :error="trends.error.value"
        :empty="points.length === 0"
        empty-title="No activity yet"
        @retry="trends.refetch()"
      >
        <DataTable :value="points" size="small" scrollable scroll-height="20rem">
          <Column field="date" header="Date" />
          <Column field="created" header="Created" />
          <Column field="completed" header="Completed" />
        </DataTable>
      </AsyncSection>
    </section>
  </div>
</template>

<style scoped>
.stats {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(160px, 1fr));
  gap: var(--space-4);
}

.stat {
  display: flex;
  flex-direction: column;
  gap: var(--space-2);
  padding: var(--space-5);
}

.stat__label {
  font-size: var(--font-size-sm);
  color: var(--color-text-muted);
}

.stat__value {
  font-size: var(--font-size-3xl);
  font-weight: var(--font-weight-bold);
}

.stat__value--danger {
  color: var(--color-danger);
}

.section-title {
  padding: var(--space-5) var(--space-5) 0;
  font-size: var(--font-size-lg);
}
</style>
