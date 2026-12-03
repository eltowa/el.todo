<script setup lang="ts">
import Button from 'primevue/button'
import { t } from '@/shared/i18n'
import { useTheme } from './theme'

const { theme, toggle } = useTheme()
</script>

<template>
  <Button
    :icon="theme === 'dark' ? 'pi pi-sun' : 'pi pi-moon'"
    :aria-label="theme === 'dark' ? t('theme.toLight') : t('theme.toDark')"
    text
    rounded
    @click="toggle"
  />
</template>
