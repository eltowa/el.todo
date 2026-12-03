<script setup lang="ts">
import { ref } from 'vue'
import { RouterLink } from 'vue-router'
import InputText from 'primevue/inputtext'
import Button from 'primevue/button'
import Message from 'primevue/message'
import { useForgotPasswordMutation } from '@/shared/auth/queries'
import { messageFor } from '@/shared/api/problem'

const email = ref('')
const sent = ref(false)
const error = ref<string | null>(null)
const forgot = useForgotPasswordMutation()

async function submit(): Promise<void> {
  error.value = null
  try {
    await forgot.mutateAsync(email.value.trim())
    sent.value = true
  } catch (caught) {
    error.value = messageFor(caught)
  }
}
</script>

<template>
  <div class="auth">
    <div class="auth__card card stack">
      <h1>Reset your password</h1>
      <Message v-if="error" severity="error" :closable="false">{{ error }}</Message>
      <Message v-if="sent" severity="success" :closable="false"
        >If that email exists, a reset link is on its way.</Message
      >
      <form v-if="!sent" class="stack" @submit.prevent="submit">
        <label class="field">
          <span>Email</span>
          <InputText v-model="email" type="email" required />
        </label>
        <Button type="submit" label="Send reset link" :loading="forgot.isPending.value" />
      </form>
      <RouterLink :to="{ name: 'login' }">Back to sign in</RouterLink>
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
}
.field {
  display: flex;
  flex-direction: column;
  gap: var(--space-2);
  font-size: var(--font-size-sm);
  font-weight: var(--font-weight-medium);
}
</style>
