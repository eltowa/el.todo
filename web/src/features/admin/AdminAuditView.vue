<script setup lang="ts">
import { computed, ref } from 'vue'
import Tabs from 'primevue/tabs'
import TabList from 'primevue/tablist'
import Tab from 'primevue/tab'
import TabPanels from 'primevue/tabpanels'
import TabPanel from 'primevue/tabpanel'
import Button from 'primevue/button'
import InputText from 'primevue/inputtext'
import DataTable from 'primevue/datatable'
import Column from 'primevue/column'
import Tag from 'primevue/tag'
import PageHeader from '@/shared/ui/PageHeader.vue'
import AsyncSection from '@/shared/ui/AsyncSection.vue'
import { useAuditEventsQuery, useEmailDeliveriesQuery } from './queries'
import { formatDateTime } from '@/shared/i18n'

const auditType = ref('')
const page = ref(1)
const pageSize = ref(25)
const audit = useAuditEventsQuery(auditType.value, page.value, pageSize.value)

const emailStatus = ref('')
const emailTemplate = ref('')
const email = useEmailDeliveriesQuery(emailStatus.value, emailTemplate.value)

const auditItems = computed(() => audit.data.value?.items ?? [])
const auditTotal = computed(() => audit.data.value?.total ?? 0)
const emailItems = computed(() => email.data.value?.items ?? [])

function searchAudit(): void {
  page.value = 1
  audit.refetch()
}

function onPage(event: { page: number; rows: number }): void {
  page.value = event.page + 1
  pageSize.value = event.rows
}

function severityForStatus(status: string): string {
  return status === 'Sent' ? 'success' : status === 'Failed' ? 'danger' : 'info'
}
</script>

<template>
  <div class="page">
    <PageHeader
      title="Audit &amp; email"
      subtitle="Security events and outbound email deliveries."
    />

    <Tabs value="audit">
      <TabList>
        <Tab value="audit">Security audit</Tab>
        <Tab value="email">Email deliveries</Tab>
      </TabList>
      <TabPanels>
        <TabPanel value="audit">
          <div class="card panel">
            <div class="row">
              <InputText
                v-model="auditType"
                placeholder="Event type (e.g. LoginFailed)"
                aria-label="Event type"
                @keyup.enter="searchAudit"
              />
              <Button label="Filter" icon="pi pi-filter" @click="searchAudit" />
            </div>
            <AsyncSection
              :loading="audit.isPending.value"
              :error="audit.error.value"
              :empty="auditItems.length === 0"
              empty-title="No audit events"
              @retry="audit.refetch()"
            >
              <DataTable
                :value="auditItems"
                :total-records="auditTotal"
                :rows="pageSize"
                :first="(page - 1) * pageSize"
                lazy
                paginator
                data-key="id"
                @page="onPage"
              >
                <Column field="occurredAt" header="When">
                  <template #body="{ data }">{{ formatDateTime(data.occurredAt) }}</template>
                </Column>
                <Column field="eventType" header="Event">
                  <template #body="{ data }"><Tag :value="data.eventType" /></template>
                </Column>
                <Column field="actorUserId" header="Actor">
                  <template #body="{ data }">{{ data.actorUserId ?? '—' }}</template>
                </Column>
                <Column field="subjectUserId" header="Subject">
                  <template #body="{ data }">{{ data.subjectUserId ?? '—' }}</template>
                </Column>
                <Column field="correlationId" header="Correlation">
                  <template #body="{ data }"
                    ><code class="subtle">{{ data.correlationId ?? '—' }}</code></template
                  >
                </Column>
              </DataTable>
            </AsyncSection>
          </div>
        </TabPanel>

        <TabPanel value="email">
          <div class="card panel">
            <div class="row">
              <InputText
                v-model="emailStatus"
                placeholder="Status (Sent, Failed…)"
                aria-label="Status"
              />
              <InputText
                v-model="emailTemplate"
                placeholder="Template key"
                aria-label="Template key"
              />
              <Button label="Filter" icon="pi pi-filter" @click="email.refetch()" />
            </div>
            <AsyncSection
              :loading="email.isPending.value"
              :error="email.error.value"
              :empty="emailItems.length === 0"
              empty-title="No email deliveries"
              @retry="email.refetch()"
            >
              <DataTable :value="emailItems" data-key="id">
                <Column field="toAddress" header="To" />
                <Column field="templateKey" header="Template" />
                <Column field="status" header="Status">
                  <template #body="{ data }"
                    ><Tag :value="data.status" :severity="severityForStatus(data.status)"
                  /></template>
                </Column>
                <Column field="attemptCount" header="Attempts" />
                <Column field="lastError" header="Last error">
                  <template #body="{ data }">{{ data.lastError ?? '—' }}</template>
                </Column>
                <Column field="createdAt" header="Created">
                  <template #body="{ data }">{{ formatDateTime(data.createdAt) }}</template>
                </Column>
              </DataTable>
            </AsyncSection>
          </div>
        </TabPanel>
      </TabPanels>
    </Tabs>
  </div>
</template>

<style scoped>
.panel {
  padding: var(--space-5);
  display: flex;
  flex-direction: column;
  gap: var(--space-4);
}
</style>
