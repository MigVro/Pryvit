import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { createTheme, MantineProvider, type MantineColorsTuple } from '@mantine/core'
import { PublicClientApplication } from '@azure/msal-browser'
import { MsalProvider } from '@azure/msal-react'
import '@mantine/core/styles.css'
import '@fontsource/arsenal/400.css'
import '@fontsource/arsenal/700.css'
import App from './App.tsx'

// Shades 6 to 9 are one colour for light mode; dark mode fills with shade 5 and writes text in 3 and 4.
function shades(tints: [string, string, string, string, string, string], color: string): MantineColorsTuple {
  return [...tints, color, color, color, color]
}

const theme = createTheme({
  primaryColor: 'plum',
  primaryShade: { light: 8, dark: 5 },
  black: '#16202E',
  headings: { fontFamily: 'Arsenal, serif' },
  colors: {
    plum: shades(['#f5f0fa', '#e8ddf2', '#cfb9e3', '#b492d4', '#b492d4', '#8550b4'], '#5B2A86'),
    green: shades(['#ecf7ef', '#d8edde', '#b0dabc', '#84c597', '#5fb378', '#2a8049'], '#1F7A3D'),
    red: shades(['#fcefee', '#f7dbd9', '#f7dbd9', '#e48b86', '#db6a63', '#c9463e'], '#B3261E'),
  },
})

const msal = new PublicClientApplication({
  auth: {
    clientId: import.meta.env.VITE_ENTRA_CLIENT_ID,
    authority: import.meta.env.VITE_ENTRA_AUTHORITY,
    knownAuthorities: import.meta.env.VITE_ENTRA_KNOWN_AUTHORITIES.split(','),
    // The app may sit under a subpath (vite build --base); at the root it stays the bare origin.
    redirectUri: window.location.origin + import.meta.env.BASE_URL.replace(/^\/$/, ''),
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
            defaultColorScheme="auto"
            cssVariablesResolver={() => ({
              variables: {},
              light: {
                '--mantine-color-dimmed': '#4A5462',
                '--mantine-color-placeholder': '#4A5462',
                // Shade 9, Mantine's hover, is the fill colour itself.
                '--mantine-color-plum-filled-hover': '#4A226D',
                '--mantine-color-green-filled-hover': '#196232',
                '--mantine-color-red-filled-hover': '#8F1E18',
              },
              dark: {
                '--mantine-color-dimmed': '#A8A8A8',
                '--mantine-color-placeholder': '#A8A8A8',
                '--mantine-color-error': 'var(--mantine-color-red-4)',
                '--mantine-color-plum-light-color': 'var(--mantine-color-plum-3)',
                '--mantine-color-red-light-color': 'var(--mantine-color-red-3)',
                '--mantine-color-gray-filled': 'var(--mantine-color-gray-7)',
                '--mantine-color-gray-filled-hover': 'var(--mantine-color-gray-8)',
              },
            })}
          >
            <App />
          </MantineProvider>
        </MsalProvider>
      </StrictMode>,
    ),
  )
