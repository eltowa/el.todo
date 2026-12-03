<script setup lang="ts">
import { computed } from 'vue'
import Button from 'primevue/button'
import { ApiError, messageFor } from '@/shared/api/problem'

const props = defineProps<{ error: unknown; retryLabel?: string }>()
const emit = defineEmits<{ retry: [] }>()

const message = computed(() => messageFor(props.error))
const correlationId = computed(() =>
  props.error instanceof ApiError ? props.error.correlationId : undefined,
)
</script>

<template>
  <div class="error-state" role="alert">
    <i class="pi pi-exclamation-triangle" aria-hidden="true" />
    <p>{{ message }}</p>
    <p v-if="correlationId" class="error-state__ref subtle">Reference: {{ correlationId }}</p>
    <Button :label="retryLabel ?? 'Try again'" icon="pi pi-refresh" text @click="emit('retry')" />
  </div>
</template>

<style scoped>
.error-state {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--space-3);
  padding: var(--space-8) var(--space-5);
  text-align: center;
  color: var(--color-danger);
}

.error-state i {
  font-size: var(--font-size-2xl);
}

.error-state p {
  margin: 0;
}

.error-state__ref {
  font-size: var(--font-size-xs);
}
</style>
