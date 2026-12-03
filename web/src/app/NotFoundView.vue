<script setup lang="ts">
import Button from 'primevue/button'
import { useRouter } from 'vue-router'

const router = useRouter()
</script>

<template>
  <div class="not-found">
    <h1>Page not found</h1>
    <p class="muted">The page you were looking for does not exist.</p>
    <Button label="Go to dashboard" icon="pi pi-home" @click="router.push({ name: 'dashboard' })" />
  </div>
</template>

<style scoped>
.not-found {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: var(--space-4);
  min-height: 60vh;
  text-align: center;
}
</style>
