import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import "@/shared/i18n"
import './index.css'
import AppProviders from '@/app/providers/index.tsx'

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <AppProviders />
  </StrictMode>,
)
