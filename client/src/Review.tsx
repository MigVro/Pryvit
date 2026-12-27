import { useEffect, useState } from 'react'
import { Button, Group, SegmentedControl, Stack, Text, TextInput } from '@mantine/core'
import type { Word } from './App.tsx'

type Props = {
  callApi: (path: string, method?: string, body?: unknown) => Promise<Response>
  playAudio: (word: Word, source?: 'audio' | 'sentence-audio') => Promise<void>
  run: (description: string, action: () => Promise<void>) => Promise<void>
  // undefined while the word list loads.
  hasWords: boolean | undefined
  onAddWords: () => void
}

// Ignores what a learner shouldn't be marked down for: case, stress marks, outer punctuation and apostrophe variants.
function normalize(text: string) {
  return (
    text
      .normalize('NFD')
      // Only the stress accents: й and ї also decompose, and their marks must stay.
      .replace(/[\u0300\u0301]/g, '')
      .normalize('NFC')
      .replace(/['’‘ʼ`]/g, "'")
      .replace(/^[\s.,!?;:…]+|[\s.,!?;:…]+$/g, '')
      .toLocaleLowerCase('uk')
  )
}

const directionKey = 'reviewDirection'

export default function Review({ callApi, playAudio, run, hasWords, onAddWords }: Props) {
  // undefined while loading; the first card is the one being asked.
  const [cards, setCards] = useState<Word[]>()
  const [shown, setShown] = useState(false)
  const [saving, setSaving] = useState(false)
  // Reverse: the translation is shown and the Ukrainian is typed.
  const [reverse, setReverse] = useState(() => localStorage.getItem(directionKey) === 'reverse')
  const [typed, setTyped] = useState('')
  // Off after a direction switch, so focus stays on the switch until the next card.
  const [focusPrompt, setFocusPrompt] = useState(true)
  const [loadFailed, setLoadFailed] = useState(false)

  async function loadDue() {
    setLoadFailed(false)
    try {
      const response = await callApi('/words/due')
      if (!response.ok) {
        throw new Error(`Loading the review failed: API returned ${response.status}`)
      }
      setCards(await response.json())
    } catch (e) {
      setLoadFailed(true)
      throw e
    }
  }

  async function answer(word: Word, knewIt: boolean) {
    setSaving(true)
    try {
      const response = await callApi(`/words/${word.id}/review`, 'POST', { knewIt })
      if (!response.ok) {
        throw new Error(`Saving the answer failed: API returned ${response.status}`)
      }
      const rest = cards!.slice(1)
      setShown(false)
      setTyped('')
      setFocusPrompt(true)
      setCards(rest.length > 0 ? rest : undefined)
      // Asking again at the end brings back the words that weren't known, and the next batch.
      if (rest.length === 0) {
        await loadDue()
      }
    } finally {
      // Buttons stay disabled until the save is done, so a double click can't move a word up two boxes.
      setSaving(false)
    }
  }

  useEffect(() => {
    void run('Loading the review', loadDue)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  if (cards === undefined) {
    if (loadFailed) {
      return (
        <Group>
          <Button onClick={() => run('Loading the review', loadDue)}>Try again</Button>
        </Group>
      )
    }
    return <Text>Loading…</Text>
  }
  const word = cards[0]
  if (!word) {
    if (hasWords === false) {
      return (
        <Stack align="center">
          <Text>No words yet.</Text>
          <Button onClick={onAddWords}>Add words</Button>
        </Stack>
      )
    }
    return (
      <Stack align="center">
        <Text ta="center">Nothing to review right now. New and due words appear here.</Text>
        <Button
          variant="default"
          onClick={() => {
            setCards(undefined)
            void run('Loading the review', loadDue)
          }}
        >
          Check again
        </Button>
      </Stack>
    )
  }

  const correct = normalize(typed) === normalize(word.ukrainian)
  const playButton = word.hasAudio && (
    <Button variant="subtle" onClick={() => run('Playing audio', () => playAudio(word))}>
      Play
    </Button>
  )
  const gradeButton = (label: string, color: string, knewIt: boolean, focus = false) => (
    <Button color={color} autoFocus={focus} disabled={saving} onClick={() => run('Saving the answer', () => answer(word, knewIt))}>
      {label}
    </Button>
  )

  return (
    <Stack align="center">
      <SegmentedControl
        data={[
          { value: 'forward', label: 'Ukrainian → English' },
          { value: 'reverse', label: 'English → Ukrainian' },
        ]}
        value={reverse ? 'reverse' : 'forward'}
        onChange={(value) => {
          setReverse(value === 'reverse')
          localStorage.setItem(directionKey, value)
          setShown(false)
          setTyped('')
          setFocusPrompt(false)
        }}
      />
      <Text size="sm" c="dimmed">
        {cards.length} left in this round
      </Text>
      {reverse && shown && (
        <Text c="dimmed" ta="center" maw="100%" style={{ overflowWrap: 'anywhere' }}>
          {word.translation}
        </Text>
      )}
      <Text
        ff="heading"
        fz="clamp(2.75rem, 12vw, 4.75rem)"
        lh={1.15}
        ta="center"
        maw="100%"
        style={{ overflowWrap: 'anywhere' }}
        lang={reverse && !shown ? 'en' : 'uk'}
      >
        {reverse && !shown ? word.translation : word.ukrainian}
      </Text>
      {!reverse && playButton}
      {!shown &&
        (reverse ? (
          <form
            onSubmit={(e) => {
              e.preventDefault()
              if (typed.trim()) {
                setShown(true)
              }
            }}
          >
            <Group>
              <TextInput
                key={word.id}
                aria-label="Ukrainian word"
                placeholder="Type it in Ukrainian"
                lang="uk"
                autoFocus={focusPrompt}
                autoComplete="off"
                value={typed}
                onChange={(e) => setTyped(e.currentTarget.value)}
              />
              <Button type="submit">Check</Button>
            </Group>
          </form>
        ) : (
          <Button key={word.id} autoFocus={focusPrompt} onClick={() => setShown(true)}>
            Show translation
          </Button>
        ))}
      {shown && (
        <>
          {reverse ? (
            <>
              <Text c={correct ? 'green' : 'red'} role="status" ta="center" maw="100%" style={{ overflowWrap: 'anywhere' }}>
                {correct ? 'Correct' : `Wrong, you typed: ${typed}`}
              </Text>
              {playButton}
            </>
          ) : (
            <Text size="lg" ta="center" maw="100%" style={{ overflowWrap: 'anywhere' }}>
              {word.translation}
            </Text>
          )}
          {word.sentence && (
            <Stack align="center" gap={4}>
              <Text lang="uk" ta="center" ff="heading" size="xl">
                {word.sentence}
              </Text>
              <Text c="dimmed" ta="center">
                {word.sentenceTranslation}
              </Text>
              {word.hasSentenceAudio && (
                <Button variant="subtle" onClick={() => run('Playing audio', () => playAudio(word, 'sentence-audio'))}>
                  Play sentence
                </Button>
              )}
            </Stack>
          )}
          <Group>
            {!reverse ? (
              <>
                {gradeButton('Knew it', 'green', true)}
                {gradeButton("Didn't", 'red', false)}
              </>
            ) : correct ? (
              gradeButton('Next, counts as right', 'green', true, true)
            ) : (
              <>
                {gradeButton('Next, counts as wrong', 'red', false, true)}
                {gradeButton('I was right', 'gray', true)}
              </>
            )}
          </Group>
        </>
      )}
    </Stack>
  )
}
