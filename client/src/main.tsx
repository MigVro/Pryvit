import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { MantineProvider } from '@mantine/core'
import { PublicClientApplication } from '@azure/msal-browser'
import { MsalProvider } from '@azure/msal-react'
import '@mantine/core/styles.css'
import App from './App.tsx'

const msal = new PublicClientApplication({
  auth: {
    clientId: import.meta.env.VITE_ENTRA_CLIENT_ID,
    authority: import.meta.env.VITE_ENTRA_AUTHORITY,
    knownAuthorities: import.meta.env.VITE_ENTRA_KNOWN_AUTHORITIES.split(','),
    redirectUri: window.location.origin,
  },
})

// MSAL must be initialized, and a returning sign-in redirect handled, before anything renders.
msal
  .initialize()
  .then(() => msal.handleRedirectPromise())
  .catch((error) => console.error('Sign-in redirect failed', error))
  .finally(() =>
    // Vite's index.html always contains #root.
    createRoot(document.getElementById('root')!).render(
      <StrictMode>
        <MsalProvider instance={msal}>
          <MantineProvider>
            <App />
          </MantineProvider>
        </MsalProvider>
      </StrictMode>,
    ),
  )
