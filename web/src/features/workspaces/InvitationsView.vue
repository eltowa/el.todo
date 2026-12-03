<script setup lang="ts">
import { computed, ref } from 'vue'
import { useRouter } from 'vue-router'
import DataTable from 'primevue/datatable'
import Column from 'primevue/column'
import Button from 'primevue/button'
import InputText from 'primevue/inputtext'
import Tag from 'primevue/tag'
import Message from 'primevue/message'
import PageHeader from '@/shared/ui/PageHeader.vue'
import AsyncSection from '@/shared/ui/AsyncSection.vue'
import { messageFor } from '@/shared/api/problem'
import { useToast } from 'primevue/usetoast'
import {
  useAcceptInvitationMutation,
  useMyInvitationsQuery,
  usePreviewInvitationMutation,
  useRejectInvitationMutation,
  type InvitationPreview,
} from './queries'
import type { Invitation } from '@/shared/api/types'
import { formatDate } from '@/shared/i18n'

const router = useRouter()
const toast = useToast()

const invitations = useMyInvitationsQuery()
const accept = useAcceptInvitationMutation()
const reject = useRejectInvitationMutation()
const preview = usePreviewInvitationMutation()

const token = ref('')
const previewResult = ref<InvitationPreview | null>(null)
const error = ref<string | null>(null)

const items = computed<Invitation[]>(() => invitations.data.value ?? [])

async function doPreview(): Promise<void> {
  error.value = null
  previewResult.value = null
  try {
    previewResult.value = await preview.mutateAsync(token.value.trim())
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function doAccept(): Promise<void> {
  error.value = null
  try {
    const result = await accept.mutateAsync(token.value.trim())
    toast.add({ severity: 'success', summary: 'Invitation accepted', life: 2500 })
    await router.push({ name: 'workspace', params: { workspaceId: result.workspaceId } })
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function doReject(): Promise<void> {
  error.value = null
  try {
    await reject.mutateAsync(token.value.trim())
    toast.add({ severity: 'success', summary: 'Invitation rejected', life: 2500 })
    token.value = ''
    previewResult.value = null
  } catch (caught) {
    error.value = messageFor(caught)
  }
}
</script>

<template>
  <div class="page">
    <PageHeader
      title="Invitations"
      subtitle="Pending invitations for your email, and an invite code."
    />

    <div class="card panel">
      <h2>Have an invite code?</h2>
      <Message v-if="error" severity="error" :closable="false">{{ error }}</Message>
      <div class="row">
        <InputText
          v-model="token"
          placeholder="Paste your invitation token"
          aria-label="Invitation token"
        />
        <Button
          label="Preview"
          icon="pi pi-search"
          :loading="preview.isPending.value"
          @click="doPreview"
        />
        <Button
          label="Accept"
          icon="pi pi-check"
          :disabled="!token"
          :loading="accept.isPending.value"
          @click="doAccept"
        />
        <Button
          label="Reject"
          icon="pi pi-times"
          outlined
          severity="danger"
          :disabled="!token"
          :loading="reject.isPending.value"
          @click="doReject"
        />
      </div>
      <p v-if="previewResult" class="muted">
        {{ previewResult.workspaceName }} — {{ previewResult.role }} ({{
          previewResult.emailMasked
        }})
      </p>
    </div>

    <AsyncSection
      :loading="invitations.isPending.value"
      :error="invitations.error.value"
      :empty="items.length === 0"
      empty-title="No pending invitations"
      empty-message="When someone invites you, it appears here."
      @retry="invitations.refetch()"
    >
      <DataTable :value="items" data-key="id">
        <Column field="email" header="Email" />
        <Column field="role" header="Role" />
        <Column field="status" header="Status">
          <template #body="{ data }"><Tag :value="data.status" /></template>
        </Column>
        <Column field="expiresAt" header="Expires">
          <template #body="{ data }">{{ formatDate(data.expiresAt) }}</template>
        </Column>
      </DataTable>
    </AsyncSection>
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
