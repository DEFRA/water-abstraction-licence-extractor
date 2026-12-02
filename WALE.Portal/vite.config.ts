import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  css: {
    // govuk-frontend's stylesheet still carries the IE `@media screen\0` hack, which
    // LightningCSS rejects outright rather than ignoring. Without this the build fails.
    lightningcss: { errorRecovery: true },
  },
})
