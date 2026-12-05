import { useState } from 'react'
import { Alert, Button, Code, Container, Group, Stack, Text, Title } from '@mantine/core'
import { InteractionRequiredAuthError } from '@azure/msal-browser'
import { AuthenticatedTemplate, UnauthenticatedTemplate, useMsal } from '@azure/msal-react'

const apiScopes = [import.meta.env.VITE_API_SCOPE]

export default function App() {
  const { instance, accounts } = useMsal()
  const [me, setMe] = useState<unknown>()
  const [error, setError] = useState<string>()

  async function callMe() {
    setError(undefined)
    try {
      const request = { scopes: apiScopes, account: accounts[0] }
      const token = await instance.acquireTokenSilent(request).catch((e) => {
        if (e instanceof InteractionRequiredAuthError) {
          return instance.acquireTokenPopup(request)
        }
        throw e
      })
      const response = await fetch(`${import.meta.env.VITE_API_URL}/me`, {
        headers: { Authorization: `Bearer ${token.accessToken}` },
      })
      if (!response.ok) {
        throw new Error(`API returned ${response.status}`)
      }
      setMe(await response.json())
    } catch (e) {
      console.error('Calling /me failed', e)
      setError(e instanceof Error ? e.message : String(e))
    }
  }

  return (
    <Container py="xl">
      <Stack>
        <Title>Pryvit</Title>
        <UnauthenticatedTemplate>
          <Button onClick={() => instance.loginRedirect({ scopes: apiScopes })}>Sign in</Button>
        </UnauthenticatedTemplate>
        <AuthenticatedTemplate>
          <Text>Signed in as {accounts[0]?.name ?? accounts[0]?.username}</Text>
          <Group>
            <Button onClick={callMe}>Who am I?</Button>
            <Button variant="default" onClick={() => instance.logoutRedirect()}>
              Sign out
            </Button>
          </Group>
          {me !== undefined && <Code block>{JSON.stringify(me, null, 2)}</Code>}
        </AuthenticatedTemplate>
        {error && <Alert color="red">{error}</Alert>}
      </Stack>
    </Container>
  )
}
