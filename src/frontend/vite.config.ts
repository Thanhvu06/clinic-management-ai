/// <reference types="vitest/config" />
import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// Vitest defaults to one worker per core minus one, which overloads dev machines when several agents test at once.
// CI runners are small, so they keep the default. VITEST_MAX_WORKERS (a number or a percentage) overrides both.
const maxWorkers = process.env.VITEST_MAX_WORKERS || (process.env.CI ? undefined : '50%')

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  test: {
    globals: true,
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    maxWorkers,
  },
})
