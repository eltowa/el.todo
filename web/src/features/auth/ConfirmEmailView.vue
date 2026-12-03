<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import Button from 'primevue/button'
import Message from 'primevue/message'
import { useConfirmEmailMutation, useResendConfirmationMutation } from '@/shared/auth/queries'
import { messageFor } from '@/shared/api/problem'

const route = useRoute()
const status = ref<'working' | 'done' | 'failed'>('working')
const error = ref<string | null>(null)
const email = ref('')

const confirm = useConfirmEmailMutation()
const resend = useResendConfirmationMutation()

onMounted(async () => {
  const userId = typeof route.query.userId === 'string' ? route.query.userId : ''
  const token = typeof route.query.token === 'string' ? route.query.token : ''
  if (!userId || !token) {
    status.value = 'failed'
    error.value = 'This confirmation link is missing its token.'
    return
  }
  try {
    await confirm.mutateAsync({ userId, token })
    status.value = 'done'
  } catch (caught) {
    status.value = 'failed'
    error.value = messageFor(caught)
  }
})

async function resendLink(): Promise<void> {
  error.value = null
  try {
    await resend.mutateAsync(email.value.trim())
    status.value = 'done'
  } catch (caught) {
    error.value = messageFor(caught)
  }
}
</script>

<template>
  <div class="auth">
    <div class="auth__card card stack">
      <h1>Email confirmation</h1>
      <Message v-if="status === 'done'" severity="success" :closable="false"
        >Your email is confirmed. You can sign in now.</Message
      >
      <Message v-if="error" severity="error" :closable="false">{{ error }}</Message>
      <template v-if="status === 'failed'">
        <label class="field">
          <span>Email</span>
          <input v-model="email" type="email" />
        </label>
        <Button label="Resend confirmation" :loading="resend.isPending.value" @click="resendLink" />
      </template>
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
}
.field input {
  padding: var(--space-3);
  border: 1px solid var(--color-border);
  border-radius: var(--radius-md);
  background-color: var(--color-surface-raised);
  color: var(--color-text);
}
</style>
