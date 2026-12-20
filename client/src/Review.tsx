import { useEffect, useState } from 'react'
import { Button, Group, Paper, Stack, Text } from '@mantine/core'
import type { Word } from './App.tsx'

type Props = {
  callApi: (path: string, method?: string, body?: unknown) => Promise<Response>
  playAudio: (word: Word, source?: 'audio' | 'sentence-audio') => Promise<void>
  run: (description: string, action: () => Promise<void>) => Promise<void>
}

export default function Review({ callApi, playAudio, run }: Props) {
  // undefined while loading; the first card is the one being asked.
  const [cards, setCards] = useState<Word[]>()
  const [shown, setShown] = useState(false)
  const [saving, setSaving] = useState(false)

  async function loadDue() {
    const response = await callApi('/words/due')
    if (!response.ok) {
      throw new Error(`Loading the review failed: API returned ${response.status}`)
    }
    setCards(await response.json())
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
    return <Text>Loading…</Text>
  }
  const word = cards[0]
  if (!word) {
    return <Text>Nothing to review right now.</Text>
  }

  return (
    <Paper withBorder p="xl">
      <Stack align="center">
        <Text size="xl" fw={700} lang="uk">
          {word.ukrainian}
        </Text>
        {word.hasAudio && (
          <Button variant="subtle" onClick={() => run('Playing audio', () => playAudio(word))}>
            Play
          </Button>
        )}
        {shown ? (
          <>
            <Text size="lg">{word.translation}</Text>
            {word.sentence && (
              <Stack align="center" gap={4}>
                <Text lang="uk" ta="center">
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
              <Button color="green" disabled={saving} onClick={() => run('Saving the answer', () => answer(word, true))}>
                Knew it
              </Button>
              <Button color="red" disabled={saving} onClick={() => run('Saving the answer', () => answer(word, false))}>
                Didn't
              </Button>
            </Group>
          </>
        ) : (
          <Button onClick={() => setShown(true)}>Show translation</Button>
        )}
      </Stack>
    </Paper>
  )
}
