<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import Tabs from 'primevue/tabs'
import TabList from 'primevue/tablist'
import Tab from 'primevue/tab'
import TabPanels from 'primevue/tabpanels'
import TabPanel from 'primevue/tabpanel'
import Button from 'primevue/button'
import InputText from 'primevue/inputtext'
import Textarea from 'primevue/textarea'
import Select from 'primevue/select'
import DataTable from 'primevue/datatable'
import Column from 'primevue/column'
import Dialog from 'primevue/dialog'
import Tag from 'primevue/tag'
import Message from 'primevue/message'
import PageHeader from '@/shared/ui/PageHeader.vue'
import AsyncSection from '@/shared/ui/AsyncSection.vue'
import { messageFor } from '@/shared/api/problem'
import { useToast } from 'primevue/usetoast'
import { useSessionStore } from '@/shared/auth/session'
import { useWorkspaceDashboardQuery, useMemberSummaryQuery } from '@/features/reporting/queries'
import {
  useAssignMemberRoleMutation,
  useMemberPermissionsQuery,
  useReplaceMemberGrantsMutation,
  useWorkspaceRolesQuery,
} from '@/features/planning/queries'
import {
  useArchiveWorkspaceMutation,
  useCancelInvitationMutation,
  useChangeMemberRoleMutation,
  useDeleteWorkspaceMutation,
  useInviteMemberMutation,
  useLeaveWorkspaceMutation,
  useRemoveMemberMutation,
  useResendInvitationMutation,
  useTransferOwnershipMutation,
  useUpdateWorkspaceMutation,
  useWorkspaceAccessQuery,
  useWorkspaceAuditQuery,
  useWorkspaceInvitationsQuery,
  useWorkspaceMembersQuery,
  useWorkspaceQuery,
} from './queries'
import type { WorkspaceMember, WorkspaceRole } from '@/shared/api/types'
import { formatDateTime, formatDate } from '@/shared/i18n'

const props = defineProps<{ workspaceId: string }>()
const router = useRouter()
const toast = useToast()
const session = useSessionStore()

const workspace = useWorkspaceQuery(props.workspaceId)
const access = useWorkspaceAccessQuery(props.workspaceId)
const members = useWorkspaceMembersQuery(props.workspaceId, 1, 100)
const invitations = useWorkspaceInvitationsQuery(props.workspaceId)
const audit = useWorkspaceAuditQuery(props.workspaceId)
const workspaceDashboard = useWorkspaceDashboardQuery(props.workspaceId)
const memberSummary = useMemberSummaryQuery(props.workspaceId)

const updateWorkspace = useUpdateWorkspaceMutation()
const archiveWorkspace = useArchiveWorkspaceMutation()
const deleteWorkspace = useDeleteWorkspaceMutation()
const transferOwnership = useTransferOwnershipMutation()
const leaveWorkspace = useLeaveWorkspaceMutation()
const inviteMember = useInviteMemberMutation()
const cancelInvitation = useCancelInvitationMutation()
const resendInvitation = useResendInvitationMutation()
const changeRole = useChangeMemberRoleMutation()
const removeMember = useRemoveMemberMutation()

const roles = useWorkspaceRolesQuery(props.workspaceId)
const permissionsVisible = ref(false)
const permissionsTarget = ref<WorkspaceMember | null>(null)
const permissionsUserId = computed(() => permissionsTarget.value?.userId ?? '')
const memberPermissions = useMemberPermissionsQuery(props.workspaceId, permissionsUserId)
const assignMemberRole = useAssignMemberRoleMutation(props.workspaceId)
const replaceGrants = useReplaceMemberGrantsMutation(props.workspaceId)

const ALL_PERMISSIONS = [
  'WorkspaceUpdate',
  'WorkspaceArchive',
  'WorkspaceDelete',
  'WorkspaceTransfer',
  'MembersView',
  'MembersInvite',
  'MembersManage',
  'TodoView',
  'TodoCreate',
  'TodoUpdate',
  'TodoComplete',
  'TodoDelete',
  'TodoAssign',
  'CommentCreate',
  'CommentModerate',
  'OrganizationManage',
  'ReportsView',
  'ReportsMembers',
  'ReportsExport',
]
const grantOptions = ['Inherit', 'Grant', 'Deny']
const grantState = reactive<Record<string, 'Inherit' | 'Grant' | 'Deny'>>({})
const customRoleSelection = ref<string | null>(null)
const builtInRoleSelection = ref<WorkspaceRole>('Member')
const customRoleOptions = computed(() =>
  (roles.data.value?.custom ?? []).map((r) => ({ label: r.name, value: r.id })),
)

watch(
  () => memberPermissions.data.value,
  (value) => {
    if (!value) return
    builtInRoleSelection.value = value.role
    customRoleSelection.value = value.customRoleId
    for (const permission of ALL_PERMISSIONS) {
      grantState[permission] = 'Inherit'
    }
    for (const grant of value.grants) {
      grantState[grant.permission] = grant.effect
    }
  },
  { immediate: true },
)

const settings = reactive({ name: '', description: '' })
const confirmName = ref('')
const transferTarget = ref<string | null>(null)
const invite = reactive<{ email: string; role: WorkspaceRole }>({ email: '', role: 'Member' })
const actionError = ref<string | null>(null)

const role = computed(() => access.data.value?.role ?? workspace.data.value?.myRole)
const isOwner = computed(() => role.value === 'Owner')
const isAdmin = computed(() => role.value === 'Owner' || role.value === 'Admin')
const canManageMembers = computed(() => isAdmin.value)
const memberItems = computed(() => members.data.value?.items ?? [])
const invitationItems = computed(() => invitations.data.value?.items ?? [])
const auditItems = computed(() => audit.data.value?.items ?? [])
const transferOptions = computed(() =>
  memberItems.value
    .filter((m) => m.role === 'Admin' || m.role === 'Member')
    .map((m) => ({ label: m.displayName, value: m.userId })),
)
const roleOptions: WorkspaceRole[] = ['Admin', 'Member', 'Guest']
const inviteRoleOptions: WorkspaceRole[] = ['Admin', 'Member', 'Guest']

watch(
  () => workspace.data.value,
  (value) => {
    if (value) {
      settings.name = value.name
      settings.description = value.description ?? ''
      if (!session.activeWorkspaceId) {
        session.setActiveWorkspace(value.id)
      }
    }
  },
  { immediate: true },
)

watch(
  () => access.data.value,
  (value) => {
    session.setWorkspaceAccess(value ?? null)
  },
  { immediate: true },
)

function ifMatch(): string {
  return `W/"${workspace.data.value?.version ?? 0}"`
}

async function run(action: () => Promise<unknown>, success: string): Promise<void> {
  actionError.value = null
  try {
    await action()
    toast.add({ severity: 'success', summary: success, life: 2500 })
  } catch (caught) {
    actionError.value = messageFor(caught)
  }
}

async function saveSettings(): Promise<void> {
  await run(
    () =>
      updateWorkspace.mutateAsync({
        id: props.workspaceId,
        ifMatch: ifMatch(),
        patch: { name: settings.name, description: settings.description || null },
      }),
    'Workspace updated',
  )
}

async function archive(): Promise<void> {
  await run(() => archiveWorkspace.mutateAsync(props.workspaceId), 'Workspace archived')
}

async function remove(): Promise<void> {
  actionError.value = null
  try {
    await deleteWorkspace.mutateAsync({ id: props.workspaceId, confirmName: confirmName.value })
    toast.add({ severity: 'success', summary: 'Workspace deleted', life: 2500 })
    await router.push({ name: 'workspaces' })
  } catch (caught) {
    actionError.value = messageFor(caught)
  }
}

async function transfer(): Promise<void> {
  if (!transferTarget.value) return
  await run(
    () =>
      transferOwnership.mutateAsync({
        id: props.workspaceId,
        targetUserId: transferTarget.value as string,
      }),
    'Ownership transferred',
  )
}

async function leave(): Promise<void> {
  await run(async () => {
    await leaveWorkspace.mutateAsync(props.workspaceId)
    await router.push({ name: 'workspaces' })
  }, 'You left the workspace')
}

async function sendInvite(): Promise<void> {
  await run(
    () =>
      inviteMember.mutateAsync({ id: props.workspaceId, email: invite.email, role: invite.role }),
    'Invitation sent',
  )
  invite.email = ''
  invite.role = 'Member'
}

async function cancel(id: string): Promise<void> {
  await run(
    () => cancelInvitation.mutateAsync({ id: props.workspaceId, invitationId: id }),
    'Invitation cancelled',
  )
}

async function resend(id: string): Promise<void> {
  await run(
    () => resendInvitation.mutateAsync({ id: props.workspaceId, invitationId: id }),
    'Invitation resent',
  )
}

async function updateRole(member: WorkspaceMember, next: WorkspaceRole): Promise<void> {
  await run(
    () => changeRole.mutateAsync({ id: props.workspaceId, userId: member.userId, role: next }),
    'Role updated',
  )
}

async function removeOne(member: WorkspaceMember): Promise<void> {
  await run(
    () => removeMember.mutateAsync({ id: props.workspaceId, userId: member.userId }),
    'Member removed',
  )
}

function openPermissions(member: WorkspaceMember): void {
  permissionsTarget.value = member
  permissionsVisible.value = true
}

async function savePermissions(): Promise<void> {
  const target = permissionsTarget.value
  if (!target) return
  await run(async () => {
    await assignMemberRole.mutateAsync({
      userId: target.userId,
      role: builtInRoleSelection.value,
      customRoleId: customRoleSelection.value,
    })
    const grants = ALL_PERMISSIONS.filter(
      (permission) => grantState[permission] && grantState[permission] !== 'Inherit',
    ).map((permission) => ({ permission, effect: grantState[permission] as 'Grant' | 'Deny' }))
    await replaceGrants.mutateAsync({ userId: target.userId, grants })
    permissionsVisible.value = false
  }, 'Permissions updated')
}

function canModify(member: WorkspaceMember): boolean {
  if (!canManageMembers.value) return false
  if (member.role === 'Owner') return false
  if (role.value === 'Admin' && member.role === 'Admin') return false
  return true
}
</script>

<template>
  <div class="page">
    <AsyncSection
      :loading="workspace.isPending.value"
      :error="workspace.error.value"
      @retry="workspace.refetch()"
    >
      <PageHeader
        :title="workspace.data.value?.name ?? 'Workspace'"
        :subtitle="workspace.data.value?.description ?? undefined"
      >
        <template #actions>
          <Tag v-if="role" :value="role" severity="info" />
          <Button
            label="Projects"
            icon="pi pi-briefcase"
            text
            @click="router.push({ name: 'projects', params: { workspaceId } })"
          />
          <Button
            label="Cycles"
            icon="pi pi-calendar"
            text
            @click="router.push({ name: 'cycles', params: { workspaceId } })"
          />
          <Button
            label="Roles"
            icon="pi pi-shield"
            text
            @click="router.push({ name: 'workspace-roles', params: { workspaceId } })"
          />
          <Button
            label="Back"
            icon="pi pi-arrow-left"
            text
            @click="router.push({ name: 'workspaces' })"
          />
        </template>
      </PageHeader>

      <Message v-if="actionError" severity="error" :closable="false">{{ actionError }}</Message>

      <Tabs value="overview">
        <TabList>
          <Tab value="overview">Overview</Tab>
          <Tab value="members">Members</Tab>
          <Tab value="invitations">Invitations</Tab>
          <Tab value="reports">Reports</Tab>
          <Tab value="audit">Audit</Tab>
        </TabList>
        <TabPanels>
          <TabPanel value="overview">
            <div class="stack">
              <div class="card panel">
                <h2>Settings</h2>
                <label class="field"
                  ><span>Name</span
                  ><InputText v-model="settings.name" :disabled="!isAdmin" maxlength="100"
                /></label>
                <label class="field"
                  ><span>Description</span
                  ><Textarea
                    v-model="settings.description"
                    :disabled="!isAdmin"
                    rows="3"
                    maxlength="1000"
                /></label>
                <div class="row">
                  <Button
                    label="Save"
                    :disabled="!isAdmin"
                    :loading="updateWorkspace.isPending.value"
                    @click="saveSettings"
                  />
                  <Button
                    v-if="isOwner"
                    label="Archive"
                    icon="pi pi-box"
                    severity="warn"
                    outlined
                    @click="archive"
                  />
                  <Button
                    v-if="!isOwner"
                    label="Leave workspace"
                    icon="pi pi-sign-out"
                    outlined
                    @click="leave"
                  />
                </div>
              </div>

              <div v-if="isOwner" class="card panel">
                <h2>Ownership</h2>
                <div class="row">
                  <Select
                    v-model="transferTarget"
                    :options="transferOptions"
                    option-label="label"
                    option-value="value"
                    placeholder="New owner"
                  />
                  <Button
                    label="Transfer ownership"
                    :disabled="!transferTarget"
                    :loading="transferOwnership.isPending.value"
                    @click="transfer"
                  />
                </div>
              </div>

              <div v-if="isOwner" class="card panel panel--danger">
                <h2>Delete workspace</h2>
                <p class="muted">Type the workspace name to confirm. This cannot be undone.</p>
                <div class="row">
                  <InputText v-model="confirmName" :placeholder="workspace.data.value?.name" />
                  <Button
                    label="Delete"
                    icon="pi pi-trash"
                    severity="danger"
                    :loading="deleteWorkspace.isPending.value"
                    @click="remove"
                  />
                </div>
              </div>
            </div>
          </TabPanel>

          <TabPanel value="members">
            <AsyncSection
              :loading="members.isPending.value"
              :error="members.error.value"
              :empty="memberItems.length === 0"
              empty-title="No members"
              @retry="members.refetch()"
            >
              <DataTable :value="memberItems" data-key="userId">
                <Column field="displayName" header="Name" />
                <Column field="email" header="Email">
                  <template #body="{ data }">{{ data.email ?? '—' }}</template>
                </Column>
                <Column field="role" header="Role">
                  <template #body="{ data }">
                    <Select
                      v-if="canModify(data)"
                      :model-value="data.role"
                      :options="roleOptions"
                      @update:model-value="(value: WorkspaceRole) => updateRole(data, value)"
                    />
                    <Tag v-else :value="data.role" />
                  </template>
                </Column>
                <Column header="Actions">
                  <template #body="{ data }">
                    <div class="row">
                      <Button
                        v-if="canManageMembers && data.role !== 'Owner'"
                        label="Permissions"
                        icon="pi pi-key"
                        text
                        size="small"
                        @click="openPermissions(data)"
                      />
                      <Button
                        v-if="canModify(data)"
                        icon="pi pi-user-minus"
                        text
                        rounded
                        severity="danger"
                        aria-label="Remove member"
                        @click="removeOne(data)"
                      />
                    </div>
                  </template>
                </Column>
              </DataTable>
            </AsyncSection>
          </TabPanel>

          <TabPanel value="invitations">
            <div class="stack">
              <div v-if="isAdmin" class="card panel">
                <h2>Invite a member</h2>
                <div class="row">
                  <InputText v-model="invite.email" type="email" placeholder="person@example.com" />
                  <Select v-model="invite.role" :options="inviteRoleOptions" />
                  <Button
                    label="Send invite"
                    icon="pi pi-send"
                    :loading="inviteMember.isPending.value"
                    @click="sendInvite"
                  />
                </div>
              </div>
              <AsyncSection
                :loading="invitations.isPending.value"
                :error="invitations.error.value"
                :empty="invitationItems.length === 0"
                empty-title="No invitations"
                @retry="invitations.refetch()"
              >
                <DataTable :value="invitationItems" data-key="id">
                  <Column field="email" header="Email" />
                  <Column field="role" header="Role" />
                  <Column field="status" header="Status">
                    <template #body="{ data }"><Tag :value="data.status" /></template>
                  </Column>
                  <Column field="expiresAt" header="Expires">
                    <template #body="{ data }">{{ formatDate(data.expiresAt) }}</template>
                  </Column>
                  <Column header="Actions">
                    <template #body="{ data }">
                      <div class="row">
                        <Button
                          label="Resend"
                          text
                          :disabled="data.status !== 'Pending'"
                          @click="resend(data.id)"
                        />
                        <Button
                          label="Cancel"
                          text
                          severity="danger"
                          :disabled="data.status !== 'Pending'"
                          @click="cancel(data.id)"
                        />
                      </div>
                    </template>
                  </Column>
                </DataTable>
              </AsyncSection>
            </div>
          </TabPanel>

          <TabPanel value="reports">
            <div class="stack">
              <AsyncSection
                :loading="workspaceDashboard.isPending.value"
                :error="workspaceDashboard.error.value"
                @retry="workspaceDashboard.refetch()"
              >
                <div class="stats">
                  <div class="stat card">
                    <span class="muted">Total</span
                    ><strong>{{ workspaceDashboard.data.value?.totals.total ?? 0 }}</strong>
                  </div>
                  <div class="stat card">
                    <span class="muted">Completed</span
                    ><strong>{{ workspaceDashboard.data.value?.totals.completed ?? 0 }}</strong>
                  </div>
                  <div class="stat card">
                    <span class="muted">Pending</span
                    ><strong>{{ workspaceDashboard.data.value?.totals.pending ?? 0 }}</strong>
                  </div>
                  <div class="stat card">
                    <span class="muted">Overdue</span
                    ><strong>{{ workspaceDashboard.data.value?.totals.overdue ?? 0 }}</strong>
                  </div>
                  <div class="stat card">
                    <span class="muted">Active members</span
                    ><strong>{{ workspaceDashboard.data.value?.activeMemberCount ?? 0 }}</strong>
                  </div>
                </div>
              </AsyncSection>

              <AsyncSection
                :loading="memberSummary.isPending.value"
                :error="memberSummary.error.value"
                @retry="memberSummary.refetch()"
              >
                <DataTable :value="memberSummary.data.value?.members ?? []" data-key="userId">
                  <Column field="displayName" header="Member" />
                  <Column field="assigned" header="Assigned" />
                  <Column field="completed" header="Completed" />
                  <Column field="overdue" header="Overdue" />
                </DataTable>
              </AsyncSection>
            </div>
          </TabPanel>

          <TabPanel value="audit">
            <AsyncSection
              :loading="audit.isPending.value"
              :error="audit.error.value"
              :empty="auditItems.length === 0"
              empty-title="No audit events"
              @retry="audit.refetch()"
            >
              <DataTable :value="auditItems" data-key="id">
                <Column field="occurredAt" header="When">
                  <template #body="{ data }">{{ formatDateTime(data.occurredAt) }}</template>
                </Column>
                <Column field="eventType" header="Event" />
                <Column field="data" header="Data">
                  <template #body="{ data }"
                    ><code class="subtle">{{ data.data }}</code></template
                  >
                </Column>
              </DataTable>
            </AsyncSection>
          </TabPanel>
        </TabPanels>
      </Tabs>
    </AsyncSection>

    <Dialog
      v-model:visible="permissionsVisible"
      header="Member permissions"
      modal
      :style="{ width: '40rem' }"
    >
      <div class="stack">
        <p class="muted">
          Adjust the role, custom role and per-permission grants for
          {{ permissionsTarget?.displayName }}.
        </p>
        <div class="row">
          <label class="field">
            <span>Base role</span>
            <Select v-model="builtInRoleSelection" :options="roleOptions" aria-label="Base role" />
          </label>
          <label class="field">
            <span>Custom role</span>
            <Select
              v-model="customRoleSelection"
              :options="customRoleOptions"
              option-label="label"
              option-value="value"
              show-clear
              placeholder="None"
              aria-label="Custom role"
            />
          </label>
        </div>

        <AsyncSection
          :loading="memberPermissions.isPending.value"
          :error="memberPermissions.error.value"
          @retry="memberPermissions.refetch()"
        >
          <p class="muted">
            Effective:
            {{ memberPermissions.data.value?.effectivePermissions.length ?? 0 }} permissions
          </p>
          <DataTable
            :value="ALL_PERMISSIONS.map((permission) => ({ permission }))"
            data-key="permission"
            scrollable
            scroll-height="18rem"
          >
            <Column field="permission" header="Permission" />
            <Column header="Override">
              <template #body="{ data }">
                <Select
                  v-model="grantState[data.permission]"
                  :options="grantOptions"
                  aria-label="Override"
                />
              </template>
            </Column>
          </DataTable>
        </AsyncSection>
      </div>
      <template #footer>
        <Button label="Cancel" text @click="permissionsVisible = false" />
        <Button
          label="Save"
          :loading="assignMemberRole.isPending.value || replaceGrants.isPending.value"
          @click="savePermissions"
        />
      </template>
    </Dialog>
  </div>
</template>

<style scoped>
.panel {
  padding: var(--space-5);
  display: flex;
  flex-direction: column;
  gap: var(--space-4);
}

.panel--danger {
  border-color: var(--color-danger);
}

.field {
  display: flex;
  flex-direction: column;
  gap: var(--space-2);
  font-size: var(--font-size-sm);
  font-weight: var(--font-weight-medium);
}

.stats {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(140px, 1fr));
  gap: var(--space-4);
}

.stat {
  display: flex;
  flex-direction: column;
  gap: var(--space-2);
  padding: var(--space-5);
}

.stat strong {
  font-size: var(--font-size-2xl);
}
</style>
