import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { createTheme, MantineProvider, type MantineColorsTuple } from '@mantine/core'
import { PublicClientApplication } from '@azure/msal-browser'
import { MsalProvider } from '@azure/msal-react'
import '@mantine/core/styles.css'
import '@fontsource/arsenal/400.css'
import '@fontsource/arsenal/700.css'
import App from './App.tsx'

// Shades 6 to 9 are one colour, so whichever Mantine picks for text or a button keeps its contrast.
function shades(tints: [string, string, string, string, string, string], color: string): MantineColorsTuple {
  return [...tints, color, color, color, color]
}

const theme = createTheme({
  primaryColor: 'plum',
  primaryShade: 8,
  black: '#16202E',
  headings: { fontFamily: 'Arsenal, serif' },
  colors: {
    plum: shades(['#f5f0fa', '#e8ddf2', '#cfb9e3', '#b492d4', '#9c70c6', '#8550b4'], '#5B2A86'),
    green: shades(['#ecf7ef', '#d8edde', '#b0dabc', '#84c597', '#5fb378', '#3a9a59'], '#1F7A3D'),
    red: shades(['#fcefee', '#f7dbd9', '#f7dbd9', '#e48b86', '#db6a63', '#c9463e'], '#B3261E'),
  },
})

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
          <MantineProvider
            theme={theme}
            cssVariablesResolver={() => ({ variables: {}, light: { '--mantine-color-dimmed': '#4A5462', '--mantine-color-placeholder': '#4A5462' }, dark: {} })}
          >
            <App />
          </MantineProvider>
        </MsalProvider>
      </StrictMode>,
    ),
  )
