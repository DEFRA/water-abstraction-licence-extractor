import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import App from './App.tsx'
import 'govuk-frontend/dist/govuk/govuk-frontend.min.css'
import '@ministryofjustice/frontend/moj/moj-frontend.min.css'
import './assets/tokens.css'
import './assets/govuk-theme.css'
import './assets/moj-theme.css'
import './assets/dark.css'
import { applyScheme, applyTheme, getStoredScheme, getStoredTheme } from './utils/theme.ts'

applyTheme(getStoredTheme())
applyScheme(getStoredScheme())

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
)
