import { useEffect, useRef, useState, type FormEvent, type KeyboardEvent } from 'react'
import {
  Alert,
  Anchor,
  Avatar,
  Box,
  Button,
  Container,
  Group,
  Pagination,
  Popover,
  Select,
  Stack,
  Tabs,
  TagsInput,
  Text,
  TextInput,
  Title,
  UnstyledButton,
  useMantineColorScheme,
  type MantineColorScheme,
} from '@mantine/core'
import { BrowserAuthError, InteractionRequiredAuthError } from '@azure/msal-browser'
import { AuthenticatedTemplate, UnauthenticatedTemplate, useMsal } from '@azure/msal-react'
import Grammar from './Grammar.tsx'
import ImportExport from './ImportExport.tsx'
import Verbs from './Verbs.tsx'
import Read from './Read.tsx'
import Review, { type Props } from './Review.tsx'

const apiScopes = [import.meta.env.VITE_API_SCOPE]

export type Word = {
  id: number
  ukrainian: string
  // The word with stress marks; null when none are known.
  stressed?: string | null
  translation: string | null
  createdAt: string
  hasAudio: boolean
  sentence: string | null
  sentenceTranslation: string | null
  sentenceForm?: string | null
  hasSentenceAudio: boolean
  isProcessed: boolean
  groups: string[]
  // Only in a case drill: the accepted answers, the one to show first.
  forms?: string[] | null
  // Only in a case or verb drill: the words before the gap.
  frame?: string | null
  // Only in a verb drill: who the form asked for agrees with.
  subject?: string | null
  // Only in the aspect drill: the word's own aspect.
  aspect?: 'perfective' | 'imperfective' | null
  // Only in an adjective drill: the word after the gap, and the gender it was chosen for.
  noun?: string | null
  gender?: string | null
}

// The worker marks a word processed when it has done all it can, including what it skipped.
const pollIntervalMs = 2000
const pollAttempts = 30
const maxGroupNameLength = 50
const pageSizes = ['10', '25', '50', '100', 'All']
const pageSizeKey = 'words.pageSize'

export default function App() {
  const { instance, accounts } = useMsal()
  const account = accounts[0]
  const { colorScheme, setColorScheme } = useMantineColorScheme()
  // undefined until the list has loaded.
  const [words, setWords] = useState<Word[]>()
  const [loadFailed, setLoadFailed] = useState(false)
  const [allGroups, setAllGroups] = useState<{ id: number; name: string }[]>([])
  // The group the word list is filtered to; null shows every word.
  const [filter, setFilter] = useState<string | null>(null)
  const [tab, setTab] = useState<string | null>('review')
  // Words made due since the Words tab was opened, to show the click worked.
  const [queued, setQueued] = useState<number[]>([])
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(() => {
    const stored = localStorage.getItem(pageSizeKey)
    return stored && pageSizes.includes(stored) ? stored : pageSizes[0]
  })
  // The words list and the review load together; a second sign-in redirect while one is starting would fail.
  const redirecting = useRef<Promise<void>>(undefined)
  const [ukrainian, setUkrainian] = useState('')
  const [translation, setTranslation] = useState('')
  // Kept after adding, so several words can go into the same group.
  const [groups, setGroups] = useState<string[]>([])
  const [error, setError] = useState<string>()
  const [adding, setAdding] = useState(false)
  // Held here so the Read tab keeps its text while another tab is open.
  const [readText, setReadText] = useState('')
  // Added words the worker hasn't finished; one polling loop serves them all.
  const unprocessed = useRef(new Set<number>())
  const attemptsLeft = useRef(0)
  // The row being edited, holding the typed values.
  const [editing, setEditing] = useState<{ id: number; ukrainian: string; translation: string; groups: string[] }>()

  async function callApi(path: string, method = 'GET', body?: unknown) {
    const request = { scopes: apiScopes, account }
    const redirectUri = `${window.location.origin}${import.meta.env.BASE_URL}redirect.html`
    const token = await instance.acquireTokenSilent({ ...request, redirectUri }).catch(async (e) => {
      if (!(e instanceof InteractionRequiredAuthError)) {
        throw e
      }
      redirecting.current ??= instance.acquireTokenRedirect(request).catch((redirectError) => {
        redirecting.current = undefined
        // Back from the sign-in page cancels the redirect.
        if (redirectError instanceof BrowserAuthError && redirectError.errorCode === 'user_cancelled') {
          throw new Error('Sign-in was cancelled.', { cause: redirectError })
        }
        throw redirectError
      })
      await redirecting.current
      // The page is leaving for sign-in, so this call never continues.
      return new Promise<never>(() => {})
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
    setLoadFailed(false)
    try {
      const response = await callApi('/words')
      if (!response.ok) {
        throw new Error(`Loading words failed: API returned ${response.status}`)
      }
      const list: Word[] = await response.json()
      setWords(list)
      return list
    } catch (e) {
      setLoadFailed(true)
      throw e
    }
  }

  async function loadGroups() {
    const response = await callApi('/groups')
    if (!response.ok) {
      throw new Error(`Loading groups failed: API returned ${response.status}`)
    }
    setAllGroups(await response.json())
  }

  // Also updates the open forms, so saving one doesn't bring back the old name.
  async function changeGroup(name: string, newName: string | null) {
    // Ignoring case, like the server: a typed "food" is the group "Food".
    const change = (names: string[]) =>
      names.flatMap((n) => (n.toLowerCase() !== name.toLowerCase() ? [n] : newName === null ? [] : [newName]))
    setGroups(change)
    setEditing((current) => current && { ...current, groups: change(current.groups) })
    await Promise.all([loadWords(), loadGroups()])
  }

  async function renameGroup(group: { id: number; name: string }) {
    const name = window.prompt('New name for the group', group.name)?.trim()
    if (!name || name === group.name) {
      return
    }
    const response = await callApi(`/groups/${group.id}`, 'PUT', { name })
    if (response.status === 409) {
      throw new Error(`You already have a group "${name}".`)
    }
    if (response.status === 400) {
      throw new Error(`A group name is at most ${maxGroupNameLength} characters.`)
    }
    // 404: deleted elsewhere; reloading removes it.
    if (!response.ok && response.status !== 404) {
      throw new Error(`Renaming the group failed: API returned ${response.status}`)
    }
    await changeGroup(group.name, response.ok ? name : null)
  }

  async function deleteGroup(group: { id: number; name: string }) {
    if (!window.confirm(`Delete the group "${group.name}"? Its words are kept.`)) {
      return
    }
    const response = await callApi(`/groups/${group.id}`, 'DELETE')
    if (!response.ok && response.status !== 404) {
      throw new Error(`Deleting the group failed: API returned ${response.status}`)
    }
    setFilter(null)
    await changeGroup(group.name, null)
  }

  async function reviewAgain(word: Word) {
    const response = await callApi(`/words/${word.id}/review-again`, 'POST')
    if (response.status === 404) {
      await loadWords()
      throw new Error('That word was deleted.')
    }
    if (!response.ok) {
      throw new Error(`Queueing the word failed: API returned ${response.status}`)
    }
    setQueued((ids) => [...ids, word.id])
  }

  async function resetGroup(group: { id: number; name: string }) {
    if (!window.confirm(`Reset the review progress of every word in "${group.name}"? This cannot be undone.`)) {
      return
    }
    const response = await callApi(`/groups/${group.id}/reset`, 'POST')
    if (response.status === 404) {
      setFilter(null)
      await changeGroup(group.name, null)
      throw new Error('That group was deleted.')
    }
    if (!response.ok) {
      throw new Error(`Resetting the group failed: API returned ${response.status}`)
    }
    const reset = words?.filter((word) => word.groups.includes(group.name)).map((word) => word.id) ?? []
    setQueued((ids) => [...ids, ...reset])
  }

  async function deleteAll() {
    const answer = window.prompt('This deletes ALL your words, groups and waiting imports and cannot be undone. Type DELETE to confirm.')
    if (answer === null) {
      return
    }
    if (answer !== 'DELETE') {
      throw new Error('Nothing was deleted: type DELETE to confirm.')
    }
    const response = await callApi('/words', 'DELETE')
    if (!response.ok) {
      throw new Error(`Deleting everything failed: API returned ${response.status}`)
    }
    // Cleared so the next save doesn't bring back a deleted group.
    setGroups([])
    setFilter(null)
    setEditing(undefined)
    await Promise.all([loadWords(), loadGroups()])
  }

  async function postWord(body: {
    ukrainian: string
    translation: string | null
    sentence: string | null
    groups?: string[]
  }) {
    const { ukrainian } = body
    const response = await callApi('/words', 'POST', body)
    if (response.status === 409) {
      throw new Error(`"${ukrainian.trim()}" is already in your list. For another meaning, type a different translation.`)
    }
    if (!response.ok) {
      throw new Error(`Adding the word failed: API returned ${response.status}`)
    }
    const added: Word = await response.json()
    return added
  }

  async function addWord() {
    let added: Word
    setAdding(true)
    // Cleared before polling, so the next word can be added while this one is processed.
    try {
      added = await postWord({ ukrainian, translation: translation || null, sentence: null, groups })
      setUkrainian('')
      setTranslation('')
      // The newest word is listed first.
      setPage(1)
    } finally {
      setAdding(false)
    }
    await Promise.all([loadWords(), loadGroups()])
    void run('Loading words', () => waitForProcessing(added.id))
  }

  async function importsAdded() {
    const [list] = await Promise.all([loadWords(), loadGroups()])
    for (const word of list.filter((w) => !w.isProcessed)) {
      void run('Loading words', () => waitForProcessing(word.id))
    }
  }

  async function addReadWord(word: string, sentence: string | null) {
    const added = await postWord({ ukrainian: word, translation: null, sentence })
    await loadWords()
    void run('Loading words', () => waitForProcessing(added.id))
  }

  async function waitForProcessing(id: number) {
    const pending = unprocessed.current
    const polling = pending.size > 0
    pending.add(id)
    attemptsLeft.current = pollAttempts
    if (polling) {
      return
    }
    try {
      while (pending.size > 0 && attemptsLeft.current-- > 0) {
        await new Promise((resolve) => setTimeout(resolve, pollIntervalMs))
        // A word added while the list loads isn't in it yet, so only check the ones waiting before.
        const waitingFor = [...pending]
        const list = await loadWords()
        for (const waiting of waitingFor) {
          const word = list.find((w) => w.id === waiting)
          if (!word || word.isProcessed) {
            pending.delete(waiting)
          }
        }
      }
      if (pending.size > 0) {
        console.warn(`Words ${[...pending].join(', ')} are not fully processed after ${pollAttempts} checks; stopped polling`)
      }
    } finally {
      pending.clear()
    }
  }

  // A second save while one runs would add the same new group twice.
  const savingEdit = useRef(false)
  const [saving, setSaving] = useState(false)

  async function saveEdit() {
    const { id, ukrainian, translation, groups } = editing!
    if (!ukrainian.trim() || savingEdit.current) {
      return
    }
    savingEdit.current = true
    setSaving(true)
    let response: Response
    try {
      response = await callApi(`/words/${id}`, 'PUT', { ukrainian, translation: translation || null, groups })
    } finally {
      savingEdit.current = false
      setSaving(false)
    }
    if (response.status === 409) {
      throw new Error(`"${ukrainian.trim()}" with that translation is already in your list.`)
    }
    if (!response.ok && response.status !== 404) {
      throw new Error(`Saving the word failed: API returned ${response.status}`)
    }
    // Another row may have been opened while this one was saving.
    setEditing((current) => (current?.id === id ? undefined : current))
    await Promise.all([loadWords(), loadGroups()])
    if (response.status === 404) {
      throw new Error('That word was deleted, so the change was not saved.')
    }
    const saved: Word = await response.json()
    if (!saved.isProcessed) {
      await waitForProcessing(id)
    }
  }

  function onEditKey(event: KeyboardEvent) {
    if (event.key === 'Enter') {
      void run('Saving the word', saveEdit)
    } else if (event.key === 'Escape') {
      setEditing(undefined)
    }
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

  async function playAudio(word: Word, source: Parameters<Props['playAudio']>[1] = 'audio') {
    const response = await callApi(`/words/${word.id}/${source}`)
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

  // Load once per signed-in account: loadWords and the account object are new on every render, the ID isn't.
  const accountId = account?.homeAccountId
  useEffect(() => {
    if (!accountId) {
      return
    }
    Promise.all([loadWords(), loadGroups()]).catch((e) => {
      console.error('Loading words failed', e)
      setError(e instanceof Error ? e.message : String(e))
    })
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [accountId])

  const groupNames = allGroups.map((group) => group.name)
  // A filter on a group that no longer exists shows every word.
  const filterGroup = allGroups.find((group) => String(group.id) === filter)
  const listed = filterGroup ? words?.filter((word) => word.groups.includes(filterGroup.name)) : words

  const perPage = pageSize === 'All' ? Infinity : Number(pageSize)
  const totalPages = Math.max(1, Math.ceil((listed?.length ?? 0) / perPage))
  // Deleting the last word of the last page leaves the page number too high.
  const currentPage = Math.min(page, totalPages)
  const pageWords = pageSize === 'All' ? listed : listed?.slice((currentPage - 1) * perPage, currentPage * perPage)

  function submitWord(event: FormEvent) {
    event.preventDefault()
    void run('Adding a word', addWord)
  }

  const userName = account?.name ?? account?.username
  const themeSelect = (
    <Select
      aria-label="Theme"
      allowDeselect={false}
      // Outside the portal, so picking a theme doesn't count as a click outside the menu.
      comboboxProps={{ withinPortal: false }}
      data={[
        { value: 'light', label: 'Light' },
        { value: 'dark', label: 'Dark' },
        { value: 'auto', label: 'System' },
      ]}
      value={colorScheme}
      onChange={(value) => setColorScheme(value as MantineColorScheme)}
    />
  )

  return (
    <Container py="xl">
      <Stack>
        <Group justify="space-between">
          <Title>Pryvit</Title>
          <UnauthenticatedTemplate>
            <Box w={110}>{themeSelect}</Box>
          </UnauthenticatedTemplate>
          <AuthenticatedTemplate>
            <Popover position="bottom-end" width={240} withArrow arrowOffset={16} shadow="md" trapFocus>
              <Popover.Target>
                <UnstyledButton aria-label={`Account menu for ${userName}`}>
                  <Group gap="xs">
                    <Avatar name={userName} color="red" radius="xl" />
                    <Text fw={700} visibleFrom="xs">
                      {userName}
                    </Text>
                  </Group>
                </UnstyledButton>
              </Popover.Target>
              <Popover.Dropdown>
                <Stack>
                  {themeSelect}
                  <Button variant="subtle" color="red" onClick={() => instance.logoutRedirect()}>
                    Logout
                  </Button>
                </Stack>
              </Popover.Dropdown>
            </Popover>
          </AuthenticatedTemplate>
        </Group>
        {error && (
          <Alert color="red" pos="sticky" top={8} style={{ zIndex: 10 }}>
            {error}
          </Alert>
        )}
        <UnauthenticatedTemplate>
          <Stack align="center" py="xl">
            <Text lang="uk" ff="heading" fz="clamp(2.75rem, 12vw, 4.75rem)" lh={1.15}>
              Привіт
            </Text>
            <Text ta="center">Learn Ukrainian words with audio and spaced repetition.</Text>
            <Button onClick={() => instance.loginRedirect({ scopes: apiScopes })}>Sign in</Button>
          </Stack>
        </UnauthenticatedTemplate>
        <AuthenticatedTemplate>
          {/* Unmounting the hidden tab makes Review fetch the due words each time it's opened. */}
          <Tabs
            value={tab}
            onChange={(value) => {
              setTab(value)
              setQueued([])
              // An import may have added words while another tab was open.
              if (value === 'words') {
                void run('Loading words', async () => void (await Promise.all([loadWords(), loadGroups()])))
              }
            }}
            keepMounted={false}
          >
            <Tabs.List mb="md">
              <Tabs.Tab value="review">Review</Tabs.Tab>
              <Tabs.Tab value="words">Words</Tabs.Tab>
              <Tabs.Tab value="read">Read</Tabs.Tab>
              <Tabs.Tab value="grammar">Grammar</Tabs.Tab>
              <Tabs.Tab value="verbs">Verbs</Tabs.Tab>
              <Tabs.Tab value="actions">Actions</Tabs.Tab>
            </Tabs.List>
            <Tabs.Panel value="words">
              <Stack>
                <form onSubmit={submitWord}>
                  <Group align="end">
                    <TextInput
                      label="Ukrainian"
                      lang="uk"
                      required
                      value={ukrainian}
                      onChange={(e) => setUkrainian(e.currentTarget.value)}
                    />
                    <TextInput
                      label="Translation"
                      value={translation}
                      onChange={(e) => setTranslation(e.currentTarget.value)}
                    />
                    <TagsInput
                      label="Groups"
                      data={groupNames}
                      value={groups}
                      onChange={setGroups}
                      maxLength={maxGroupNameLength}
                      // Fixed: a tag committed on blur would widen the box and move Add from under the click.
                      w={260}
                    />
                    <Button type="submit" loading={adding}>
                      Add
                    </Button>
                  </Group>
                </form>
                {words === undefined && loadFailed && (
                  <Group>
                    <Button onClick={() => run('Loading words', async () => void (await Promise.all([loadWords(), loadGroups()])))}>Try again</Button>
                  </Group>
                )}

                {allGroups.length > 0 && (
                  <Group align="end" gap="xs">
                    <Select
                      label="Show group"
                      placeholder="All words"
                      clearable
                      data={allGroups.map((group) => ({ value: String(group.id), label: group.name }))}
                      value={filter}
                      onChange={(value) => {
                        setFilter(value)
                        setPage(1)
                      }}
                    />
                    {filterGroup && (
                      <>
                        <Button variant="default" onClick={() => run('Renaming the group', () => renameGroup(filterGroup))}>
                          Rename
                        </Button>
                        <Button variant="default" onClick={() => run('Resetting the group', () => resetGroup(filterGroup))}>
                          Reset progress
                        </Button>
                        <Button
                          variant="subtle"
                          color="red"
                          onClick={() => run('Deleting the group', () => deleteGroup(filterGroup))}
                        >
                          Delete group
                        </Button>
                      </>
                    )}
                  </Group>
                )}
                {filterGroup && listed?.length === 0 && <Text c="dimmed">No words in this group.</Text>}

                <Box component="ul" m={0} p={0} style={{ listStyle: 'none' }}>
                  {pageWords?.map((word) => (
                    <Box
                      component="li"
                      key={word.id}
                      py="xs"
                      style={{ borderBottom: '1px solid var(--mantine-color-default-border)' }}
                    >
                      {editing?.id === word.id ? (
                        <Stack gap="xs">
                          <TextInput
                            aria-label="Ukrainian"
                            lang="uk"
                            autoFocus
                            value={editing.ukrainian}
                            onChange={(e) => setEditing({ ...editing, ukrainian: e.currentTarget.value })}
                            onKeyDown={onEditKey}
                          />
                          <TextInput
                            aria-label="Translation"
                            placeholder="Empty: translate again"
                            value={editing.translation}
                            onChange={(e) => setEditing({ ...editing, translation: e.currentTarget.value })}
                            onKeyDown={onEditKey}
                          />
                          <TagsInput
                            aria-label="Groups"
                            placeholder="Groups"
                            data={groupNames}
                            value={editing.groups}
                            onChange={(groups) => setEditing((current) => current && { ...current, groups })}
                            maxLength={maxGroupNameLength}
                          />
                          <Group gap="xs">
                            <Button
                              size="compact-sm"
                              disabled={!editing.ukrainian.trim()}
                              loading={saving}
                              onClick={() => run('Saving the word', saveEdit)}
                            >
                              Save
                            </Button>
                            <Button size="compact-sm" variant="default" onClick={() => setEditing(undefined)}>
                              Cancel
                            </Button>
                          </Group>
                        </Stack>
                      ) : (
                        <Group justify="space-between" gap="xs">
                          <Box style={{ flex: '1 1 12rem', minWidth: 0, overflowWrap: 'anywhere' }}>
                            <Text lang="uk">{word.stressed ?? word.ukrainian}</Text>
                            {word.translation && (
                              <Text size="sm" c="dimmed">
                                {word.translation}
                              </Text>
                            )}
                            {word.groups.length > 0 && (
                              <Text size="xs" c="dimmed">
                                {word.groups.join(', ')}
                              </Text>
                            )}
                            {!word.isProcessed && (!word.translation || !word.hasAudio) && (
                              <Text size="sm" c="dimmed" fs="italic">
                                Not ready yet
                              </Text>
                            )}
                          </Box>
                          <Group gap="xs">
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
                            {word.hasSentenceAudio && (
                              <Button
                                size="compact-sm"
                                variant="subtle"
                                aria-label={`Play sentence for ${word.ukrainian}`}
                                onClick={() => run('Playing audio', () => playAudio(word, 'sentence-audio'))}
                              >
                                Sentence
                              </Button>
                            )}
                            {word.translation && (
                              <Button
                                size="compact-sm"
                                variant="subtle"
                                aria-label={`Review ${word.ukrainian} again`}
                                disabled={queued.includes(word.id)}
                                onClick={() => run('Queueing the word', () => reviewAgain(word))}
                              >
                                {queued.includes(word.id) ? 'Queued' : 'Again'}
                              </Button>
                            )}
                            <Button
                              size="compact-sm"
                              variant="subtle"
                              aria-label={`Edit ${word.ukrainian}`}
                              onClick={() =>
                                setEditing({
                                  id: word.id,
                                  ukrainian: word.ukrainian,
                                  translation: word.translation ?? '',
                                  groups: word.groups,
                                })
                              }
                            >
                              Edit
                            </Button>
                            <Button
                              size="compact-sm"
                              variant="subtle"
                              color="red"
                              aria-label={`Delete ${word.ukrainian}`}
                              onClick={() => run('Deleting a word', () => deleteWord(word))}
                            >
                              Delete
                            </Button>
                          </Group>
                        </Group>
                      )}
                    </Box>
                  ))}
                </Box>
                {(listed?.length ?? 0) > Number(pageSizes[0]) && (
                  <Group justify="space-between">
                    <Group gap="xs">
                      <Text size="sm" fw={700}>
                        Rows
                      </Text>
                      <Select
                        aria-label="Rows per page"
                        size="xs"
                        w={80}
                        allowDeselect={false}
                        data={pageSizes}
                        value={pageSize}
                        onChange={(value) => {
                          setPageSize(value!)
                          setPage(1)
                          localStorage.setItem(pageSizeKey, value!)
                        }}
                      />
                    </Group>
                    {totalPages > 1 && (
                      <Pagination
                        total={totalPages}
                        value={currentPage}
                        onChange={setPage}
                        getControlProps={(control) => ({ 'aria-label': `${control} page` })}
                      />
                    )}
                  </Group>
                )}
              </Stack>
            </Tabs.Panel>
            <Tabs.Panel value="actions">
              <Stack>
                <ImportExport callApi={callApi} run={run} words={words} onAdded={importsAdded} />
                {(!!words?.length || allGroups.length > 0) && (
                  <Group mt="xl">
                    <Button
                      variant="subtle"
                      color="red"
                      size="compact-sm"
                      onClick={() => run('Deleting everything', deleteAll)}
                    >
                      Delete all words
                    </Button>
                  </Group>
                )}
              </Stack>
            </Tabs.Panel>
            <Tabs.Panel value="read">
              <Read text={readText} onTextChange={setReadText} words={words} addWord={addReadWord} run={run} />
            </Tabs.Panel>
            <Tabs.Panel value="grammar">
              <Grammar
                callApi={callApi}
                playAudio={playAudio}
                run={run}
                hasWords={words && words.length > 0}
                groups={allGroups}
                onAddWords={() => setTab('words')}
              />
            </Tabs.Panel>
            <Tabs.Panel value="verbs">
              <Verbs
                callApi={callApi}
                playAudio={playAudio}
                run={run}
                hasWords={words && words.length > 0}
                groups={allGroups}
                onAddWords={() => setTab('words')}
              />
            </Tabs.Panel>
            <Tabs.Panel value="review">
              <Review
                words={words}
                callApi={callApi}
                playAudio={playAudio}
                run={run}
                hasWords={words && words.length > 0}
                groups={allGroups}
                onAddWords={() => setTab('words')}
              />
            </Tabs.Panel>
          </Tabs>
          <Text size="xs" c="dimmed" ta="center">
            Stress marks, word forms, noun genders and aspect partners from{' '}
            <Anchor inherit href="https://en.wiktionary.org" target="_blank" rel="noreferrer">
              Wiktionary
            </Anchor>{' '}
            (
            <Anchor inherit href="https://creativecommons.org/licenses/by-sa/4.0/" target="_blank" rel="noreferrer">
              CC BY-SA 4.0
            </Anchor>
            )
          </Text>
        </AuthenticatedTemplate>
      </Stack>
    </Container>
  )
}
