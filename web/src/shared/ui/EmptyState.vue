<script setup lang="ts">
withDefaults(defineProps<{ title?: string; message?: string; icon?: string }>(), {
  title: 'Nothing here yet',
  message: '',
  icon: 'pi pi-inbox',
})
</script>

<template>
  <div class="empty-state" role="status">
    <i :class="icon" aria-hidden="true" />
    <h3>{{ title }}</h3>
    <p v-if="message" class="muted">{{ message }}</p>
    <div class="empty-state__action">
      <slot />
    </div>
  </div>
</template>

<style scoped>
.empty-state {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--space-3);
  padding: var(--space-10) var(--space-5);
  text-align: center;
  color: var(--color-text-muted);
}

.empty-state i {
  font-size: var(--font-size-3xl);
  color: var(--color-text-subtle);
}

.empty-state h3 {
  font-size: var(--font-size-lg);
  color: var(--color-text);
}

.empty-state p {
  margin: 0;
  max-width: 32ch;
}

.empty-state__action:empty {
  display: none;
}
</style>
