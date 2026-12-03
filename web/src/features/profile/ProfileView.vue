<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue'
import Tabs from 'primevue/tabs'
import TabList from 'primevue/tablist'
import Tab from 'primevue/tab'
import TabPanels from 'primevue/tabpanels'
import TabPanel from 'primevue/tabpanel'
import Button from 'primevue/button'
import InputText from 'primevue/inputtext'
import Password from 'primevue/password'
import Message from 'primevue/message'
import Tag from 'primevue/tag'
import DataTable from 'primevue/datatable'
import Column from 'primevue/column'
import PageHeader from '@/shared/ui/PageHeader.vue'
import AsyncSection from '@/shared/ui/AsyncSection.vue'
import { messageFor } from '@/shared/api/problem'
import { useToast } from 'primevue/usetoast'
import {
  useCancelAccountDeletionMutation,
  useChangeEmailMutation,
  useChangePasswordMutation,
  useConfirmEmailChangeMutation,
  useDeleteAccountMutation,
  useDisableMfaMutation,
  useEnableMfaMutation,
  useProfileQuery,
  useRegenerateRecoveryCodesMutation,
  useRevokeOtherSessionsMutation,
  useRevokeSessionMutation,
  useSessionsQuery,
  useSetupMfaMutation,
  useUpdatePreferencesMutation,
  useUpdateProfileMutation,
} from './queries'
import { formatDate, formatDateTime } from '@/shared/i18n'

const toast = useToast()

const profile = useProfileQuery()
const sessions = useSessionsQuery()

const updateProfile = useUpdateProfileMutation()
const updatePreferences = useUpdatePreferencesMutation()
const changePassword = useChangePasswordMutation()
const changeEmail = useChangeEmailMutation()
const confirmEmailChange = useConfirmEmailChangeMutation()
const setupMfa = useSetupMfaMutation()
const enableMfa = useEnableMfaMutation()
const regenerateCodes = useRegenerateRecoveryCodesMutation()
const disableMfa = useDisableMfaMutation()
const revokeSession = useRevokeSessionMutation()
const revokeOthers = useRevokeOtherSessionsMutation()
const deleteAccount = useDeleteAccountMutation()
const cancelDeletion = useCancelAccountDeletionMutation()

const error = ref<string | null>(null)
const info = ref<string | null>(null)
const recoveryCodes = ref<string[] | null>(null)
const mfaSetup = ref<{ sharedKey: string; otpauthUri: string } | null>(null)

const profileForm = reactive({ displayName: '', avatarUrl: '', timeZoneId: 'UTC', locale: 'en' })
const preferencesForm = reactive({ timeZoneId: 'UTC', locale: 'en' })
const passwordForm = reactive({ currentPassword: '', newPassword: '' })
const emailForm = reactive({ newEmail: '', password: '', token: '' })
const mfaForm = reactive({ password: '', code: '' })
const sessionsForm = reactive({ password: '' })
const deleteForm = reactive({ password: '', confirmation: '' })

const sessionsList = computed(() => sessions.data.value?.items ?? [])
const mfaEnabled = computed(() => profile.data.value?.mfaEnabled ?? false)

watch(
  () => profile.data.value,
  (value) => {
    if (!value) return
    profileForm.displayName = value.displayName
    profileForm.avatarUrl = value.avatarUrl ?? ''
    profileForm.timeZoneId = value.timeZoneId
    profileForm.locale = value.locale
    preferencesForm.timeZoneId = value.timeZoneId
    preferencesForm.locale = value.locale
  },
  { immediate: true },
)

function reset(): void {
  error.value = null
  info.value = null
}

async function run(action: () => Promise<unknown>, success: string): Promise<void> {
  reset()
  try {
    await action()
    toast.add({ severity: 'success', summary: success, life: 2500 })
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function saveProfile(): Promise<void> {
  await run(
    () =>
      updateProfile.mutateAsync({
        displayName: profileForm.displayName,
        avatarUrl: profileForm.avatarUrl || null,
        timeZoneId: profileForm.timeZoneId,
        locale: profileForm.locale,
      }),
    'Profile saved',
  )
}

async function savePreferences(): Promise<void> {
  await run(
    () =>
      updatePreferences.mutateAsync({
        timeZoneId: preferencesForm.timeZoneId,
        locale: preferencesForm.locale,
      }),
    'Preferences saved',
  )
}

async function submitPassword(): Promise<void> {
  await run(async () => {
    await changePassword.mutateAsync({ ...passwordForm })
    passwordForm.currentPassword = ''
    passwordForm.newPassword = ''
  }, 'Password changed')
}

async function requestEmailChange(): Promise<void> {
  await run(async () => {
    await changeEmail.mutateAsync({ newEmail: emailForm.newEmail, password: emailForm.password })
    emailForm.password = ''
    info.value = 'Check the new address for a confirmation link.'
  }, 'Confirmation sent')
}

async function confirmNewEmail(): Promise<void> {
  await run(async () => {
    await confirmEmailChange.mutateAsync({ newEmail: emailForm.newEmail, token: emailForm.token })
    emailForm.token = ''
  }, 'Email updated')
}

async function startMfaSetup(): Promise<void> {
  reset()
  try {
    mfaSetup.value = await setupMfa.mutateAsync(mfaForm.password)
    mfaForm.password = ''
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function finishMfaEnable(): Promise<void> {
  reset()
  try {
    const result = await enableMfa.mutateAsync(mfaForm.code)
    recoveryCodes.value = result.recoveryCodes
    mfaSetup.value = null
    mfaForm.code = ''
    toast.add({ severity: 'success', summary: 'MFA enabled', life: 2500 })
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function regenerate(): Promise<void> {
  reset()
  try {
    const result = await regenerateCodes.mutateAsync(mfaForm.password)
    recoveryCodes.value = result.recoveryCodes
    mfaForm.password = ''
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function turnOffMfa(): Promise<void> {
  await run(async () => {
    await disableMfa.mutateAsync({ password: mfaForm.password, code: mfaForm.code })
    mfaForm.password = ''
    mfaForm.code = ''
  }, 'MFA disabled')
}

async function revoke(id: string): Promise<void> {
  await run(() => revokeSession.mutateAsync(id), 'Session revoked')
}

async function revokeAll(): Promise<void> {
  await run(async () => {
    await revokeOthers.mutateAsync(sessionsForm.password)
    sessionsForm.password = ''
  }, 'Other sessions revoked')
}

async function removeAccount(): Promise<void> {
  await run(async () => {
    const result = await deleteAccount.mutateAsync({ ...deleteForm })
    info.value = `Account scheduled for deletion on ${formatDate(result.purgeAt)}.`
  }, 'Account deletion requested')
}

async function undoDeletion(): Promise<void> {
  await run(() => cancelDeletion.mutateAsync(), 'Account deletion cancelled')
}
</script>

<template>
  <div class="page">
    <PageHeader
      title="Profile &amp; security"
      subtitle="Manage your account, sign-in methods and sessions."
    />

    <Message v-if="error" severity="error" :closable="false">{{ error }}</Message>
    <Message v-if="info" severity="info" :closable="false">{{ info }}</Message>

    <AsyncSection
      :loading="profile.isPending.value"
      :error="profile.error.value"
      @retry="profile.refetch()"
    >
      <Tabs value="profile">
        <TabList>
          <Tab value="profile">Profile</Tab>
          <Tab value="preferences">Preferences</Tab>
          <Tab value="security">Security</Tab>
          <Tab value="sessions">Sessions</Tab>
          <Tab value="danger">Danger zone</Tab>
        </TabList>
        <TabPanels>
          <TabPanel value="profile">
            <div class="card panel">
              <label class="field"
                ><span>Display name</span
                ><InputText v-model="profileForm.displayName" maxlength="100"
              /></label>
              <label class="field"
                ><span>Avatar URL</span><InputText v-model="profileForm.avatarUrl" maxlength="500"
              /></label>
              <div class="row">
                <Tag :value="profile.data.value?.email ?? ''" />
                <Tag
                  :value="
                    profile.data.value?.emailConfirmed ? 'Email confirmed' : 'Email unconfirmed'
                  "
                  :severity="profile.data.value?.emailConfirmed ? 'success' : 'warn'"
                />
              </div>
              <div>
                <Button
                  label="Save profile"
                  :loading="updateProfile.isPending.value"
                  @click="saveProfile"
                />
              </div>
            </div>
          </TabPanel>

          <TabPanel value="preferences">
            <div class="card panel">
              <label class="field"
                ><span>Time zone (IANA)</span
                ><InputText v-model="preferencesForm.timeZoneId" placeholder="Europe/London"
              /></label>
              <label class="field"
                ><span>Locale</span><InputText v-model="preferencesForm.locale" placeholder="en"
              /></label>
              <div>
                <Button
                  label="Save preferences"
                  :loading="updatePreferences.isPending.value"
                  @click="savePreferences"
                />
              </div>
            </div>
          </TabPanel>

          <TabPanel value="security">
            <div class="stack">
              <div class="card panel">
                <h2>Change password</h2>
                <label class="field"
                  ><span>Current password</span
                  ><Password v-model="passwordForm.currentPassword" :feedback="false" toggle-mask
                /></label>
                <label class="field"
                  ><span>New password</span
                  ><Password v-model="passwordForm.newPassword" toggle-mask
                /></label>
                <div>
                  <Button
                    label="Change password"
                    :loading="changePassword.isPending.value"
                    @click="submitPassword"
                  />
                </div>
              </div>

              <div class="card panel">
                <h2>Change email</h2>
                <label class="field"
                  ><span>New email</span><InputText v-model="emailForm.newEmail" type="email"
                /></label>
                <label class="field"
                  ><span>Current password</span
                  ><Password v-model="emailForm.password" :feedback="false" toggle-mask
                /></label>
                <div>
                  <Button
                    label="Request change"
                    :loading="changeEmail.isPending.value"
                    @click="requestEmailChange"
                  />
                </div>
                <label class="field"
                  ><span>Confirmation token</span><InputText v-model="emailForm.token"
                /></label>
                <div>
                  <Button
                    label="Confirm new email"
                    outlined
                    :loading="confirmEmailChange.isPending.value"
                    @click="confirmNewEmail"
                  />
                </div>
              </div>

              <div class="card panel">
                <h2>Two-factor authentication</h2>
                <Tag
                  :value="mfaEnabled ? 'Enabled' : 'Disabled'"
                  :severity="mfaEnabled ? 'success' : 'secondary'"
                />
                <template v-if="!mfaEnabled">
                  <label class="field"
                    ><span>Current password</span
                    ><Password v-model="mfaForm.password" :feedback="false" toggle-mask
                  /></label>
                  <div>
                    <Button
                      label="Start setup"
                      :loading="setupMfa.isPending.value"
                      @click="startMfaSetup"
                    />
                  </div>
                  <div v-if="mfaSetup" class="mfa-setup">
                    <p class="muted">Add this key to your authenticator app:</p>
                    <code>{{ mfaSetup.sharedKey }}</code>
                    <label class="field"
                      ><span>Verification code</span
                      ><InputText v-model="mfaForm.code" inputmode="numeric"
                    /></label>
                    <Button
                      label="Enable MFA"
                      :loading="enableMfa.isPending.value"
                      @click="finishMfaEnable"
                    />
                  </div>
                </template>
                <template v-else>
                  <label class="field"
                    ><span>Current password</span
                    ><Password v-model="mfaForm.password" :feedback="false" toggle-mask
                  /></label>
                  <div class="row">
                    <Button
                      label="Regenerate recovery codes"
                      outlined
                      :loading="regenerateCodes.isPending.value"
                      @click="regenerate"
                    />
                  </div>
                  <label class="field"
                    ><span>Verification code (to disable)</span
                    ><InputText v-model="mfaForm.code" inputmode="numeric"
                  /></label>
                  <div>
                    <Button
                      label="Disable MFA"
                      severity="danger"
                      outlined
                      :loading="disableMfa.isPending.value"
                      @click="turnOffMfa"
                    />
                  </div>
                </template>
                <div v-if="recoveryCodes" class="recovery">
                  <p class="muted">
                    Store these recovery codes somewhere safe. They are shown once.
                  </p>
                  <ul>
                    <li v-for="code in recoveryCodes" :key="code">
                      <code>{{ code }}</code>
                    </li>
                  </ul>
                </div>
              </div>
            </div>
          </TabPanel>

          <TabPanel value="sessions">
            <div class="stack">
              <AsyncSection
                :loading="sessions.isPending.value"
                :error="sessions.error.value"
                :empty="sessionsList.length === 0"
                empty-title="No active sessions"
                @retry="sessions.refetch()"
              >
                <DataTable :value="sessionsList" data-key="id" size="small">
                  <Column field="userAgent" header="Device">
                    <template #body="{ data }">{{ data.userAgent ?? 'Unknown device' }}</template>
                  </Column>
                  <Column field="ipAddress" header="IP">
                    <template #body="{ data }">{{ data.ipAddress ?? '—' }}</template>
                  </Column>
                  <Column field="lastSeenAt" header="Last seen">
                    <template #body="{ data }">{{ formatDateTime(data.lastSeenAt) }}</template>
                  </Column>
                  <Column header="Current">
                    <template #body="{ data }"
                      ><Tag v-if="data.isCurrent" value="This device" severity="success"
                    /></template>
                  </Column>
                  <Column header="Actions">
                    <template #body="{ data }">
                      <Button label="Revoke" text severity="danger" @click="revoke(data.id)" />
                    </template>
                  </Column>
                </DataTable>
              </AsyncSection>
              <div class="card panel">
                <h2>Sign out other sessions</h2>
                <label class="field"
                  ><span>Current password</span
                  ><Password v-model="sessionsForm.password" :feedback="false" toggle-mask
                /></label>
                <div>
                  <Button
                    label="Revoke other sessions"
                    outlined
                    :loading="revokeOthers.isPending.value"
                    @click="revokeAll"
                  />
                </div>
              </div>
            </div>
          </TabPanel>

          <TabPanel value="danger">
            <div class="card panel panel--danger">
              <h2>Delete account</h2>
              <p class="muted">This schedules your account for deletion after a grace period.</p>
              <label class="field"
                ><span>Current password</span
                ><Password v-model="deleteForm.password" :feedback="false" toggle-mask
              /></label>
              <label class="field"
                ><span>Type your email to confirm</span
                ><InputText v-model="deleteForm.confirmation"
              /></label>
              <div class="row">
                <Button
                  label="Delete account"
                  severity="danger"
                  :loading="deleteAccount.isPending.value"
                  @click="removeAccount"
                />
                <Button
                  label="Cancel deletion"
                  outlined
                  :loading="cancelDeletion.isPending.value"
                  @click="undoDeletion"
                />
              </div>
            </div>
          </TabPanel>
        </TabPanels>
      </Tabs>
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

.mfa-setup,
.recovery {
  display: flex;
  flex-direction: column;
  gap: var(--space-3);
}

.recovery ul {
  list-style: none;
  margin: 0;
  padding: 0;
  display: grid;
  grid-template-columns: repeat(2, 1fr);
  gap: var(--space-2);
}
</style>
