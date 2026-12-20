import { useEffect, useState, type FormEvent } from 'react'
import { Alert, Button, Code, Container, Group, Stack, Table, Tabs, Text, TextInput, Title } from '@mantine/core'
import { InteractionRequiredAuthError } from '@azure/msal-browser'
import { AuthenticatedTemplate, UnauthenticatedTemplate, useMsal } from '@azure/msal-react'
import Review from './Review.tsx'

const apiScopes = [import.meta.env.VITE_API_SCOPE]

export type Word = { id: number; ukrainian: string; translation: string | null; createdAt: string; hasAudio: boolean }

// The worker translates and then generates audio, so hasAudio means it is done with the word.
const pollIntervalMs = 2000
const pollAttempts = 10

export default function App() {
  const { instance, accounts } = useMsal()
  const account = accounts[0]
  const [me, setMe] = useState<unknown>()
  const [words, setWords] = useState<Word[]>([])
  const [ukrainian, setUkrainian] = useState('')
  const [translation, setTranslation] = useState('')
  const [error, setError] = useState<string>()

  async function callApi(path: string, method = 'GET', body?: unknown) {
    const request = { scopes: apiScopes, account }
    const token = await instance.acquireTokenSilent(request).catch((e) => {
      if (e instanceof InteractionRequiredAuthError) {
        return instance.acquireTokenPopup(request)
      }
      throw e
    })
    return fetch(`${import.meta.env.VITE_API_URL}${path}`, {
      method,
      headers: {
        Authorization: `Bearer ${token.accessToken}`,
        ...(body !== undefined && { 'Content-Type': 'application/json' }),
      },
      body: body !== undefined ? JSON.stringify(body) : undefined,
    })
  }

  async function run(description: string, action: () => Promise<void>) {
    setError(undefined)
    try {
      await action()
    } catch (e) {
      console.error(`${description} failed`, e)
      setError(e instanceof Error ? e.message : String(e))
    }
  }

  async function loadWords() {
    const response = await callApi('/words')
    if (!response.ok) {
      throw new Error(`Loading words failed: API returned ${response.status}`)
    }
    const list: Word[] = await response.json()
    setWords(list)
    return list
  }

  async function addWord() {
    const response = await callApi('/words', 'POST', { ukrainian, translation: translation || null })
    if (response.status === 409) {
      throw new Error(`"${ukrainian.trim()}" is already in your list.`)
    }
    if (!response.ok) {
      throw new Error(`Adding the word failed: API returned ${response.status}`)
    }
    const added: Word = await response.json()
    setUkrainian('')
    setTranslation('')
    await loadWords()
    for (let attempt = 0; attempt < pollAttempts; attempt++) {
      await new Promise((resolve) => setTimeout(resolve, pollIntervalMs))
      const list = await loadWords()
      if (list.find((w) => w.id === added.id)?.hasAudio ?? true) {
        return
      }
    }
    console.warn(`Word ${added.id} has no audio after ${pollAttempts} checks; stopped polling`)
  }

  async function deleteWord(word: Word) {
    if (!window.confirm(`Delete "${word.ukrainian}"? This cannot be undone.`)) {
      return
    }
    const response = await callApi(`/words/${word.id}`, 'DELETE')
    // 404: already deleted, for example in another tab; reloading removes the row.
    if (!response.ok && response.status !== 404) {
      throw new Error(`Deleting the word failed: API returned ${response.status}`)
    }
    await loadWords()
  }

  async function playAudio(word: Word) {
    const response = await callApi(`/words/${word.id}/audio`)
    if (!response.ok) {
      throw new Error(`Loading the audio failed: API returned ${response.status}`)
    }
    const url = URL.createObjectURL(await response.blob())
    const player = new Audio(url)
    player.onended = () => URL.revokeObjectURL(url)
    try {
      await player.play()
    } catch (e) {
      URL.revokeObjectURL(url)
      throw e
    }
  }

  async function callMe() {
    const response = await callApi('/me')
    if (!response.ok) {
      throw new Error(`API returned ${response.status}`)
    }
    setMe(await response.json())
  }

  // Load once per signed-in account: loadWords and the account object are new on every render, the ID isn't.
  const accountId = account?.homeAccountId
  useEffect(() => {
    if (!accountId) {
      return
    }
    loadWords().catch((e) => {
      console.error('Loading words failed', e)
      setError(e instanceof Error ? e.message : String(e))
    })
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [accountId])

  function submitWord(event: FormEvent) {
    event.preventDefault()
    void run('Adding a word', addWord)
  }

  return (
    <Container py="xl">
      <Stack>
        <Title>Pryvit</Title>
        <UnauthenticatedTemplate>
          <Button onClick={() => instance.loginRedirect({ scopes: apiScopes })}>Sign in</Button>
        </UnauthenticatedTemplate>
        <AuthenticatedTemplate>
          <Text>Signed in as {account?.name ?? account?.username}</Text>
          <Group>
            <Button onClick={() => run('Calling /me', callMe)}>Who am I?</Button>
            <Button variant="default" onClick={() => instance.logoutRedirect()}>
              Sign out
            </Button>
          </Group>
          {me !== undefined && <Code block>{JSON.stringify(me, null, 2)}</Code>}

          {/* Unmounting the hidden tab makes Review fetch the due words each time it's opened. */}
          <Tabs defaultValue="words" keepMounted={false}>
            <Tabs.List mb="md">
              <Tabs.Tab value="words">Words</Tabs.Tab>
              <Tabs.Tab value="review">Review</Tabs.Tab>
            </Tabs.List>
            <Tabs.Panel value="words">
              <Stack>
                <form onSubmit={submitWord}>
                  <Group align="end">
                    <TextInput
                      label="Ukrainian"
                      required
                      value={ukrainian}
                      onChange={(e) => setUkrainian(e.currentTarget.value)}
                    />
                    <TextInput
                      label="Translation"
                      value={translation}
                      onChange={(e) => setTranslation(e.currentTarget.value)}
                    />
                    <Button type="submit">Add</Button>
                  </Group>
                </form>

                <Table>
                  <Table.Thead>
                    <Table.Tr>
                      <Table.Th>Ukrainian</Table.Th>
                      <Table.Th>Translation</Table.Th>
                      <Table.Th>Audio</Table.Th>
                      <Table.Th />
                    </Table.Tr>
                  </Table.Thead>
                  <Table.Tbody>
                    {words.map((word) => (
                      <Table.Tr key={word.id}>
                        <Table.Td>{word.ukrainian}</Table.Td>
                        <Table.Td>{word.translation}</Table.Td>
                        <Table.Td>
                          {word.hasAudio && (
                            <Button
                              size="compact-sm"
                              variant="subtle"
                              aria-label={`Play ${word.ukrainian}`}
                              onClick={() => run('Playing audio', () => playAudio(word))}
                            >
                              Play
                            </Button>
                          )}
                        </Table.Td>
                        <Table.Td>
                          <Button
                            size="compact-sm"
                            variant="subtle"
                            color="red"
                            aria-label={`Delete ${word.ukrainian}`}
                            onClick={() => run('Deleting a word', () => deleteWord(word))}
                          >
                            Delete
                          </Button>
                        </Table.Td>
                      </Table.Tr>
                    ))}
                  </Table.Tbody>
                </Table>
              </Stack>
            </Tabs.Panel>
            <Tabs.Panel value="review">
              <Review callApi={callApi} playAudio={playAudio} run={run} />
            </Tabs.Panel>
          </Tabs>
        </AuthenticatedTemplate>
        {error && <Alert color="red">{error}</Alert>}
      </Stack>
    </Container>
  )
}
