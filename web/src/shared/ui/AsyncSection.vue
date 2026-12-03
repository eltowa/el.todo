<script setup lang="ts">
import Skeleton from 'primevue/skeleton'
import ErrorState from './ErrorState.vue'
import EmptyState from './EmptyState.vue'

withDefaults(
  defineProps<{
    loading: boolean
    error?: unknown
    empty?: boolean
    emptyTitle?: string
    emptyMessage?: string
    rows?: number
  }>(),
  { error: undefined, empty: false, emptyTitle: 'Nothing here yet', emptyMessage: '', rows: 3 },
)

const emit = defineEmits<{ retry: [] }>()
</script>

<template>
  <div v-if="loading" class="async-loading" aria-busy="true" aria-live="polite">
    <Skeleton v-for="row in rows" :key="row" height="2.5rem" border-radius="var(--radius-md)" />
    <span class="sr-only">Loading…</span>
  </div>
  <ErrorState v-else-if="error" :error="error" @retry="emit('retry')" />
  <EmptyState v-else-if="empty" :title="emptyTitle" :message="emptyMessage">
    <slot name="empty-action" />
  </EmptyState>
  <slot v-else />
</template>

<style scoped>
.async-loading {
  display: flex;
  flex-direction: column;
  gap: var(--space-3);
}
</style>
