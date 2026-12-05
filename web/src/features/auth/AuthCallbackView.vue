<script setup lang="ts">
import { onMounted } from 'vue'
import { useRouter } from 'vue-router'
import { storeAuthTokens } from '@/shared/auth/token'

const router = useRouter()

onMounted(async () => {
  const params = new URLSearchParams(window.location.hash.replace(/^#/, ''))
  const accessToken = params.get('access_token')
  const refreshToken = params.get('refresh_token')
  if (accessToken && refreshToken) {
    storeAuthTokens({
      accessToken,
      refreshToken,
      expiresAt: params.get('expires_at') ?? undefined,
      persistent: params.get('persistent') === 'true',
    })
    await router.replace({ name: 'dashboard' })
    return
  }

  await router.replace({ name: 'login' })
})
</script>

<template>
  <main class="auth">
    <div class="auth__card card">
      <p>Signing you in…</p>
    </div>
  </main>
</template>
