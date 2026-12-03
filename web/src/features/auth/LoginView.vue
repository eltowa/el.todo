<script setup lang="ts">
import { computed, ref } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import InputText from 'primevue/inputtext'
import Password from 'primevue/password'
import Button from 'primevue/button'
import Checkbox from 'primevue/checkbox'
import Message from 'primevue/message'
import {
  useLoginMutation,
  useRecoveryCodeMutation,
  useVerifyMfaMutation,
} from '@/shared/auth/queries'
import { useSessionStore } from '@/shared/auth/session'
import { messageFor } from '@/shared/api/problem'

const email = ref('')
const password = ref('')
const persistent = ref(false)
const step = ref<'credentials' | 'mfa' | 'recovery'>('credentials')
const code = ref('')
const rememberBrowser = ref(false)
const error = ref<string | null>(null)

const login = useLoginMutation()
const mfa = useVerifyMfaMutation()
const recovery = useRecoveryCodeMutation()
const session = useSessionStore()
const router = useRouter()
const route = useRoute()

const busy = computed(
  () => login.isPending.value || mfa.isPending.value || recovery.isPending.value,
)

function redirectTarget(): string {
  const redirect = route.query.redirect
  return typeof redirect === 'string' ? redirect : '/dashboard'
}

async function finish(): Promise<void> {
  session.clear()
  await router.push(redirectTarget())
}

async function submitCredentials(): Promise<void> {
  error.value = null
  try {
    const result = await login.mutateAsync({
      email: email.value.trim(),
      password: password.value,
      persistent: persistent.value,
    })
    if (result.status === 'MfaRequired') {
      step.value = 'mfa'
      return
    }
    await finish()
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function submitMfa(): Promise<void> {
  error.value = null
  try {
    await mfa.mutateAsync({ code: code.value.trim(), rememberBrowser: rememberBrowser.value })
    await finish()
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function submitRecovery(): Promise<void> {
  error.value = null
  try {
    await recovery.mutateAsync(code.value.trim())
    await finish()
  } catch (caught) {
    error.value = messageFor(caught)
  }
}
</script>

<template>
  <div class="auth">
    <div class="auth__card card">
      <div class="auth__brand">
        <i class="pi pi-check-circle" aria-hidden="true" />
        <span>el.todo</span>
      </div>
      <h1>Sign in</h1>

      <Message v-if="error" severity="error" :closable="false">{{ error }}</Message>

      <form v-if="step === 'credentials'" class="stack" @submit.prevent="submitCredentials">
        <label class="field">
          <span>Email</span>
          <InputText v-model="email" type="email" autocomplete="username" required />
        </label>
        <label class="field">
          <span>Password</span>
          <Password
            v-model="password"
            :feedback="false"
            toggle-mask
            autocomplete="current-password"
            required
          />
        </label>
        <label class="field field--inline">
          <Checkbox v-model="persistent" binary input-id="persistent" />
          <span>Keep me signed in</span>
        </label>
        <Button type="submit" label="Sign in" :loading="busy" />
        <div class="auth__links">
          <RouterLink :to="{ name: 'forgot-password' }">Forgot password?</RouterLink>
          <RouterLink :to="{ name: 'register' }">Create an account</RouterLink>
        </div>
      </form>

      <form v-else-if="step === 'mfa'" class="stack" @submit.prevent="submitMfa">
        <p class="muted">Enter the 6-digit code from your authenticator app.</p>
        <label class="field">
          <span>Verification code</span>
          <InputText v-model="code" inputmode="numeric" autocomplete="one-time-code" required />
        </label>
        <label class="field field--inline">
          <Checkbox v-model="rememberBrowser" binary input-id="remember" />
          <span>Remember this browser</span>
        </label>
        <Button type="submit" label="Verify" :loading="busy" />
        <Button type="button" label="Use a recovery code" text @click="step = 'recovery'" />
      </form>

      <form v-else class="stack" @submit.prevent="submitRecovery">
        <p class="muted">Enter one of your recovery codes.</p>
        <label class="field">
          <span>Recovery code</span>
          <InputText v-model="code" autocomplete="one-time-code" required />
        </label>
        <Button type="submit" label="Sign in" :loading="busy" />
        <Button type="button" label="Back" text @click="step = 'mfa'" />
      </form>
    </div>
  </div>
</template>

<style scoped>
.auth {
  display: flex;
  align-items: center;
  justify-content: center;
  min-height: 100vh;
  padding: var(--space-6);
  background-color: var(--color-surface-sunken);
}

.auth__card {
  width: 100%;
  max-width: 420px;
  padding: var(--space-8);
  display: flex;
  flex-direction: column;
  gap: var(--space-5);
}

.auth__brand {
  display: flex;
  align-items: center;
  gap: var(--space-3);
  color: var(--color-primary);
  font-weight: var(--font-weight-bold);
}

.auth__links {
  display: flex;
  justify-content: space-between;
  font-size: var(--font-size-sm);
}

.field {
  display: flex;
  flex-direction: column;
  gap: var(--space-2);
  font-size: var(--font-size-sm);
  font-weight: var(--font-weight-medium);
}

.field--inline {
  flex-direction: row;
  align-items: center;
  gap: var(--space-3);
}
</style>
