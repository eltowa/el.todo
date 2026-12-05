import { fileURLToPath, URL } from 'node:url'
import { defineConfig } from 'vitest/config'
import vue from '@vitejs/plugin-vue'

const apiTarget = process.env.VITE_API_TARGET ?? 'https://localhost:7141'

export default defineConfig({
  plugins: [vue()],
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
  },
  server: {
    port: 5173,
    proxy: {
      '/api': {
        target: apiTarget,
        changeOrigin: true,
        secure: false,
      },
    },
  },
  test: {
    environment: 'jsdom',
    globals: true,
    include: ['src/**/*.spec.ts'],
    setupFiles: ['./tests/setup.ts'],
    coverage: {
      provider: 'v8',
      reporter: ['text', 'json-summary', 'cobertura'],
      reportsDirectory: './coverage',
      include: ['src/**/*.{ts,vue}'],
      exclude: ['src/**/*.spec.ts', 'src/**/*.d.ts', 'src/main.ts', 'src/env.d.ts', 'src/test/**'],
      thresholds: {
        // Vitest 5 / coverage-v8 5 uses AST-accurate remapping and counts the
        // lines Vue generates for templates, unlike the legacy remapper that
        // produced the earlier 80/70 web baseline. These values are the
        // accurate-metric baseline; the backend gate stays at 80/70.
        lines: 55,
        branches: 55,
        statements: 55,
      },
    },
  },
})
