<script setup lang="ts">
import { ref } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import InputText from 'primevue/inputtext'
import Password from 'primevue/password'
import Button from 'primevue/button'
import Message from 'primevue/message'
import { useRegisterMutation } from '@/shared/auth/queries'
import { messageFor } from '@/shared/api/problem'

const email = ref('')
const displayName = ref('')
const password = ref('')
const error = ref<string | null>(null)
const done = ref(false)

const register = useRegisterMutation()
const route = useRoute()

async function submit(): Promise<void> {
  error.value = null
  try {
    const invitationToken =
      typeof route.query.invitation === 'string' ? route.query.invitation : undefined
    await register.mutateAsync({
      email: email.value.trim(),
      displayName: displayName.value.trim(),
      password: password.value,
      invitationToken,
    })
    done.value = true
  } catch (caught) {
    error.value = messageFor(caught)
  }
}
</script>

<template>
  <div class="auth">
    <div class="auth__card card">
      <h1>Create your account</h1>
      <Message v-if="error" severity="error" :closable="false">{{ error }}</Message>
      <Message v-if="done" severity="success" :closable="false">
        Check your inbox for a confirmation link.
      </Message>
      <form v-if="!done" class="stack" @submit.prevent="submit">
        <label class="field">
          <span>Display name</span>
          <InputText v-model="displayName" required maxlength="100" />
        </label>
        <label class="field">
          <span>Email</span>
          <InputText v-model="email" type="email" autocomplete="email" required />
        </label>
        <label class="field">
          <span>Password</span>
          <Password v-model="password" toggle-mask autocomplete="new-password" required />
        </label>
        <Button type="submit" label="Create account" :loading="register.isPending.value" />
        <div class="auth__links">
          <RouterLink :to="{ name: 'login' }">Already have an account?</RouterLink>
        </div>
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

.auth__links {
  display: flex;
  justify-content: center;
  font-size: var(--font-size-sm);
}

.field {
  display: flex;
  flex-direction: column;
  gap: var(--space-2);
  font-size: var(--font-size-sm);
  font-weight: var(--font-weight-medium);
}
</style>
