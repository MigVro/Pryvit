import { useEffect, useState, type ReactNode } from 'react'
import { Accordion, Button, Group, List, Select, Stack, Text, TextInput } from '@mantine/core'
import type { Props } from './Review.tsx'
import { normalize } from './normalize.ts'

// The pronouns in the order of each case's forms below; the API holds the same forms.
const pronouns = ['я', 'ти', 'він, воно', 'вона', 'ми', 'ви', 'вони']

const lessons = {
  genitive: {
    title: 'the genitive (родовий відмінок)',
    forms: ['мене', 'тебе', 'його, нього', 'її, неї', 'нас', 'вас', 'їх, них'],
  },
  dative: {
    title: 'the dative (давальний відмінок)',
    forms: ['мені', 'тобі', 'йому', 'їй', 'нам', 'вам', 'їм'],
  },
  accusative: {
    title: 'the accusative (знахідний відмінок)',
    forms: ['мене', 'тебе', 'його, нього', 'її, неї', 'нас', 'вас', 'їх, них'],
  },
  instrumental: {
    title: 'the instrumental (орудний відмінок)',
    forms: ['мною', 'тобою', 'ним', 'нею', 'нами', 'вами', 'ними'],
  },
  locative: {
    title: 'the locative (місцевий відмінок)',
    forms: ['мені', 'тобі', 'ньому', 'ній', 'нас', 'вас', 'них'],
  },
}

type Case = keyof typeof lessons
type Card = { pronoun: string; frame: string; form: string }

const caseKey = 'pronounCase'

export default function Pronouns({ callApi, run }: Pick<Props, 'callApi' | 'run'>) {
  const [chosen, setChosen] = useState<Case>(() => {
    const stored = localStorage.getItem(caseKey)
    return stored && stored in lessons ? (stored as Case) : 'accusative'
  })
  const lesson = lessons[chosen]
  const rules = (
    <>
      <List spacing={4}>
        {pronouns.map((pronoun, i) => (
          <List.Item key={pronoun}>
            <span lang="uk">
              {pronoun} → {lesson.forms[i]}
            </span>
          </List.Item>
        ))}
      </List>
      <Text>
        After most prepositions the third person starts with <span lang="uk">н</span> (<span lang="uk">без нього</span>,
        but <span lang="uk">бачу його</span> and <span lang="uk">завдяки йому</span>).
      </Text>
    </>
  )

  return (
    <Stack>
      <Select
        aria-label="Case to drill"
        allowDeselect={false}
        data={Object.keys(lessons).map((value) => ({ value, label: value[0].toUpperCase() + value.slice(1) }))}
        value={chosen}
        onChange={(value) => {
          setChosen(value as Case)
          localStorage.setItem(caseKey, value!)
        }}
      />
      <Accordion variant="separated">
        <Accordion.Item value="lesson">
          <Accordion.Control>Lesson: pronouns in {lesson.title}</Accordion.Control>
          <Accordion.Panel>
            <Stack gap="xs">{rules}</Stack>
          </Accordion.Panel>
        </Accordion.Item>
      </Accordion>
      <Drill key={chosen} callApi={callApi} run={run} grammaticalCase={chosen} rules={rules} />
    </Stack>
  )
}

type DrillProps = Pick<Props, 'callApi' | 'run'> & { grammaticalCase: Case; rules: ReactNode }

function Drill({ callApi, run, grammaticalCase, rules }: DrillProps) {
  // undefined while loading; the first card is the one asked.
  const [cards, setCards] = useState<Card[]>()
  const [loadFailed, setLoadFailed] = useState(false)
  const [typed, setTyped] = useState('')
  const [shown, setShown] = useState(false)
  // The first hint shows the rules, each further one a letter of the answer.
  const [hints, setHints] = useState(0)
  // Off for the first card, so focus stays on the case picker until a card is answered.
  const [focusPrompt, setFocusPrompt] = useState(false)
  // Kept with its card, so a late response isn't shown under another one.
  const [translated, setTranslated] = useState<{ card: Card; sentence: string; translation: string }>()

  async function load() {
    setLoadFailed(false)
    try {
      const response = await callApi(`/pronouns/drill?case=${grammaticalCase}`)
      if (!response.ok) {
        throw new Error(`Loading the drill failed: API returned ${response.status}`)
      }
      setCards(await response.json())
    } catch (e) {
      setLoadFailed(true)
      throw e
    }
  }

  useEffect(() => {
    void run('Loading the drill', load)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  const card = cards?.[0]
  if (!card) {
    return (
      <Stack align="center">
        {loadFailed ? (
          <Button onClick={() => run('Loading the drill', load)}>Try again</Button>
        ) : (
          <Text>Loading…</Text>
        )}
      </Stack>
    )
  }

  const query = `case=${grammaticalCase}&pronoun=${encodeURIComponent(card.pronoun)}&frame=${encodeURIComponent(card.frame)}`
  const correct = normalize(typed) === normalize(card.form)

  async function translate(asked: Card) {
    const response = await callApi(`/pronouns/sentence?${query}`)
    if (!response.ok) {
      throw new Error(`Translating the sentence failed: API returned ${response.status}`)
    }
    setTranslated({ card: asked, ...(await response.json()) })
  }

  async function play() {
    const response = await callApi(`/pronouns/audio?${query}`)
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

  function next() {
    const rest = cards!.slice(1)
    setTyped('')
    setShown(false)
    setHints(0)
    setFocusPrompt(true)
    if (rest.length > 0) {
      setCards(rest)
    } else {
      setCards(undefined)
      void run('Loading the drill', load)
    }
  }

  return (
    <Stack align="center">
      <Text size="sm" c="dimmed">
        {cards.length} left in this round
      </Text>
      {!shown ? (
        <>
          <Text lang="uk" ta="center" ff="heading" size="xl">
            {card.frame} _____ ({card.pronoun}).
          </Text>
          <form
            onSubmit={(e) => {
              e.preventDefault()
              if (typed.trim()) {
                setShown(true)
                void run('Translating the sentence', () => translate(card))
              }
            }}
          >
            <Group>
              <TextInput
                key={`${card.pronoun} ${card.frame}`}
                aria-label="Pronoun form"
                placeholder="Pronoun form"
                lang="uk"
                autoFocus={focusPrompt}
                autoComplete="off"
                value={typed}
                onChange={(e) => setTyped(e.currentTarget.value)}
              />
              <Button type="submit">Check</Button>
              <Button variant="default" disabled={hints > card.form.length} onClick={() => setHints(hints + 1)}>
                Hint
              </Button>
            </Group>
          </form>
          {hints > 0 && (
            <Stack gap="xs" maw="100%">
              {hints > 1 && (
                <Text lang="uk" role="status" ta="center" ff="heading" size="xl">
                  {card.form.slice(0, hints - 1)}…
                </Text>
              )}
              {rules}
            </Stack>
          )}
        </>
      ) : (
        <>
          <Text lang="uk" ff="heading" fz="clamp(2.75rem, 12vw, 4.75rem)" lh={1.15} ta="center">
            {card.form}
          </Text>
          <Text c={correct ? 'green' : 'red'} role="status" ta="center" maw="100%" style={{ overflowWrap: 'anywhere' }}>
            {correct ? 'Correct' : `Wrong, you typed: ${typed}`}
          </Text>
          {translated?.card === card && (
            <Stack align="center" gap={4} maw="100%">
              <Text lang="uk" ta="center" ff="heading" size="xl">
                {translated.sentence}
              </Text>
              <Text c="dimmed" ta="center">
                {translated.translation}
              </Text>
            </Stack>
          )}
          <Button variant="subtle" onClick={() => run('Playing audio', play)}>
            Play
          </Button>
          <Button autoFocus onClick={next}>
            Next
          </Button>
        </>
      )}
    </Stack>
  )
}
