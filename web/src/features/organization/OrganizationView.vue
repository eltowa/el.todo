<script setup lang="ts">
import { computed, ref } from 'vue'
import Select from 'primevue/select'
import PageHeader from '@/shared/ui/PageHeader.vue'
import OrganizationPanel from './OrganizationPanel.vue'
import { useWorkspaceAccessQuery, useWorkspacesQuery } from '@/features/workspaces/queries'

const scope = ref<string>('personal')
const workspaces = useWorkspacesQuery(1, 100)

const options = computed(() => [
  { label: 'Personal', value: 'personal' },
  ...(workspaces.data.value?.items ?? []).map((workspace) => ({
    label: workspace.name,
    value: workspace.id,
  })),
])

const workspaceId = computed(() => (scope.value === 'personal' ? null : scope.value))
const access = useWorkspaceAccessQuery(workspaceId.value ?? '')

const canManage = computed(() => {
  if (scope.value === 'personal') return true
  return access.data.value?.permissions.includes('OrganizationManage') ?? false
})
</script>

<template>
  <div class="page">
    <PageHeader title="Categories &amp; tags" subtitle="Organise todos with categories and tags.">
      <template #actions>
        <Select
          v-model="scope"
          :options="options"
          option-label="label"
          option-value="value"
          aria-label="Scope"
        />
      </template>
    </PageHeader>

    <OrganizationPanel kind="categories" :workspace-id="workspaceId" :can-manage="canManage" />
    <OrganizationPanel kind="tags" :workspace-id="workspaceId" :can-manage="canManage" />
  </div>
</template>
