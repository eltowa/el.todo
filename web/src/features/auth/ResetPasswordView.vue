<script setup lang="ts">
import { ref } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import InputText from 'primevue/inputtext'
import Password from 'primevue/password'
import Button from 'primevue/button'
import Message from 'primevue/message'
import { useResetPasswordMutation } from '@/shared/auth/queries'
import { messageFor } from '@/shared/api/problem'

const route = useRoute()
const router = useRouter()
const email = ref(typeof route.query.email === 'string' ? route.query.email : '')
const token = ref(typeof route.query.token === 'string' ? route.query.token : '')
const password = ref('')
const error = ref<string | null>(null)
const reset = useResetPasswordMutation()

async function submit(): Promise<void> {
  error.value = null
  try {
    await reset.mutateAsync({
      email: email.value.trim(),
      token: token.value,
      newPassword: password.value,
    })
    await router.push({ name: 'login' })
  } catch (caught) {
    error.value = messageFor(caught)
  }
}
</script>

<template>
  <div class="auth">
    <div class="auth__card card stack">
      <h1>Choose a new password</h1>
      <Message v-if="error" severity="error" :closable="false">{{ error }}</Message>
      <form class="stack" @submit.prevent="submit">
        <label class="field">
          <span>Email</span>
          <InputText v-model="email" type="email" required />
        </label>
        <label class="field">
          <span>New password</span>
          <Password v-model="password" toggle-mask autocomplete="new-password" required />
        </label>
        <Button type="submit" label="Reset password" :loading="reset.isPending.value" />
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
