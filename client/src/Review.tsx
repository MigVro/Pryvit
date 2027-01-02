import { useEffect, useState, type ReactNode } from 'react'
import { Button, Group, SegmentedControl, Select, Stack, Text, TextInput } from '@mantine/core'
import type { Word } from './App.tsx'
import { gap, normalize } from './normalize.ts'

export type Props = {
  callApi: (path: string, method?: string, body?: unknown) => Promise<Response>
  playAudio: (word: Word, source?: 'audio' | 'sentence-audio' | `drill-audio?direction=${string}`) => Promise<void>
  run: (description: string, action: () => Promise<void>) => Promise<void>
  // undefined while the word list loads.
  hasWords: boolean | undefined
  // The whole list, to see which spellings have several meanings.
  words?: Word[]
  onAddWords: () => void
  groups: { id: number; name: string }[]
  // Drills this case of the nouns instead of offering the word directions.
  grammar?: 'nominative' | 'accusative' | 'locative' | 'genitive' | 'dative' | 'instrumental' | 'vocative'
    // Not a case: the noun after a number, which has no audio.
    | 'numeral'
  // Drills that case in the plural.
  plural?: boolean
  // Drills this tense of the verbs instead, or their partner of the other aspect.
  tense?: 'present' | 'past' | 'future' | 'aspect'
  // Drills this case of the adjectives instead.
  adjective?: 'nominative' | 'genitive' | 'dative' | 'accusative' | 'instrumental' | 'locative'
  // Drills the noun after a preposition instead.
  preposition?: boolean
  // Drills мій, моя or моє before the noun instead.
  possessive?: boolean
  // Drills the noun's declension group, picked from four buttons.
  declension?: boolean
  // The drill's rule table, offered as the first hint.
  rules?: ReactNode
}

const directionKey = 'reviewDirection'
const groupKey = 'reviewGroup'
export default function Review({ callApi, playAudio, run, hasWords, onAddWords, groups, grammar, plural, tense, adjective, preposition, possessive, declension, words, rules }: Props) {
  // The case, verb and adjective drills bring their own direction, frame and accepted answers.
  const drill = grammar ?? tense ?? adjective ?? (preposition ? 'preposition' : possessive ? 'gender' : declension ? 'declension' : undefined)
  // The ID of the only group to review; null reviews every word.
  const [group, setGroup] = useState(() => localStorage.getItem(groupKey))
  // undefined while loading; the words not yet graded in this round.
  const [cards, setCards] = useState<Word[]>()
  const [index, setIndex] = useState(0)
  const [shown, setShown] = useState(false)
  const [saving, setSaving] = useState(false)
  // Reverse: the translation is shown and the Ukrainian is typed. Listening: the word is heard before it is seen.
  // Fill in: the word is typed into a gap in its sentence.
  const [direction, setDirection] = useState<string>(
    () =>
      (tense && `verb${tense[0].toUpperCase()}${tense.slice(1)}`) ??
      (adjective && `adjective${adjective[0].toUpperCase()}${adjective.slice(1)}`) ??
      (preposition ? 'preposition' : possessive ? 'gender' : declension ? 'declension' : undefined) ??
      (grammar && plural ? `plural${grammar[0].toUpperCase()}${grammar.slice(1)}` : grammar) ??
      localStorage.getItem(directionKey) ??
      'forward',
  )
  const typing = direction !== 'forward' && direction !== 'listening'
  const [typed, setTyped] = useState('')
  // Hints asked for this card: the first shows the rules, each further one a letter of the answer.
  const [hints, setHints] = useState(0)
  // Off after a direction switch or Previous/Next, so focus stays on that control until a card is graded.
  const [focusPrompt, setFocusPrompt] = useState(true)
  const [loadFailed, setLoadFailed] = useState(false)
  // Kept with its card, so a late response isn't shown under another one.
  const [drillSentence, setDrillSentence] = useState<{ card: Word; sentence: string; translation: string }>()

  function rememberGroup(id: string | null) {
    setGroup(id)
    if (id) {
      localStorage.setItem(groupKey, id)
    } else {
      localStorage.removeItem(groupKey)
    }
  }

  // The group and direction are passed in when they have just changed and the state is still the old one.
  async function loadDue(groupId = group, reviewed = direction) {
    setLoadFailed(false)
    try {
      const path = `/words/due?direction=${reviewed}`
      let response = await callApi(groupId ? `${path}&groupId=${groupId}` : path)
      // The remembered group has been deleted.
      if (response.status === 404 && groupId) {
        rememberGroup(null)
        response = await callApi(path)
      }
      if (!response.ok) {
        throw new Error(`Loading the review failed: API returned ${response.status}`)
      }
      setCards(await response.json())
      setIndex(0)
    } catch (e) {
      setLoadFailed(true)
      throw e
    }
  }

  async function answer(word: Word, knewIt: boolean) {
    setSaving(true)
    try {
      const response = await callApi(`/words/${word.id}/review`, 'POST', { knewIt, direction })
      // 404: the word was deleted elsewhere, so its card leaves the round like a graded one.
      if (!response.ok && response.status !== 404) {
        throw new Error(`Saving the answer failed: API returned ${response.status}`)
      }
      const rest = cards!.filter((card) => card.id !== word.id)
      // The next card moves into this place; after the last one, back to the first skipped.
      setIndex(index < rest.length ? index : 0)
      setShown(false)
      setTyped('')
      setHints(0)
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

  function move(step: number) {
    setIndex(index + step)
    setShown(false)
    setTyped('')
    setHints(0)
    setFocusPrompt(false)
  }

  useEffect(() => {
    void run('Loading the review', () => loadDue())
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  // Drops the round, so the cards of another group or direction are loaded.
  function reload(groupId: string | null, reviewed: string) {
    setCards(undefined)
    setShown(false)
    setTyped('')
    setHints(0)
    setFocusPrompt(false)
    void run('Loading the review', () => loadDue(groupId, reviewed))
  }

  // One load or save at a time, so an earlier choice's words can't arrive last.
  const busy = saving || (cards === undefined && !loadFailed)

  const groupPicker = groups.length > 0 && (
    <Select
      aria-label="Group to review"
      placeholder="All words"
      clearable
      disabled={busy}
      data={groups.map((g) => ({ value: String(g.id), label: g.name }))}
      value={group}
      onChange={(id) => {
        rememberGroup(id)
        reload(id, direction)
      }}
    />
  )
  const directionPicker = !drill && (
    <SegmentedControl
      disabled={busy}
      data={[
        { value: 'forward', label: 'UK → EN' },
        { value: 'reverse', label: 'EN → UK' },
        { value: 'listening', label: 'Listen' },
        { value: 'fill', label: 'Fill in' },
      ]}
      value={direction}
      onChange={(value) => {
        setDirection(value)
        localStorage.setItem(directionKey, value)
        reload(group, value)
      }}
    />
  )

  if (cards === undefined) {
    return (
      <Stack align="center">
        {groupPicker}
        {directionPicker}
        {loadFailed ? (
          <Button onClick={() => run('Loading the review', () => loadDue())}>Try again</Button>
        ) : (
          <Text>Loading…</Text>
        )}
      </Stack>
    )
  }
  const word = cards[index]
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
        {groupPicker}
        {directionPicker}
        <Text ta="center">
          Nothing to review right now. {adjective ? 'Due adjectives from your words' : grammar || preposition || possessive || declension ? 'Due nouns from your words' : tense ? 'Due verbs from your words' : 'New and due words'} appear here.
        </Text>
        <Button
          variant="default"
          onClick={() => {
            setCards(undefined)
            void run('Loading the review', () => loadDue())
          }}
        >
          Check again
        </Button>
      </Stack>
    )
  }

  // A word without audio is shown, so it can still be reviewed.
  const heardOnly = direction === 'listening' && !shown && word.hasAudio
  // Without a stored form an inflected word isn't found; without a gap the card is asked as EN → UK.
  const form = word.sentenceForm ?? word.ukrainian
  const answers = drill ? (word.forms ?? []) : undefined
  const lemma = word.stressed ?? word.ukrainian
  const gapped = drill
    ? tense === 'aspect'
      ? `${lemma} (${word.aspect}) → _____ (${word.aspect === 'perfective' ? 'imperfective' : 'perfective'})`
      : declension
      ? lemma
      : possessive
      ? `_____ (${lemma}).`
      : `${word.frame} _____${word.noun ? ` ${word.noun}` : ''} (${lemma}).`
    : direction === 'fill' && word.sentence
      ? gap(word.sentence, form)
      : undefined
  // A gap takes only the form the sentence uses.
  const expected = answers ? answers[0] : gapped ? form : word.ukrainian
  const correct = (answers ?? [expected]).some((answer) => normalize(typed) === normalize(answer))
  // Without the stress mark, so that it doesn't count as a letter.
  const letters = expected.replace(/\u0301/g, '')
  // With several meanings, the sentence tells which is asked; its translation would give the answer away.
  const spelling = word.ukrainian.toLowerCase()
  const severalMeanings = (words?.filter((w) => w.ukrainian.toLowerCase() === spelling).length ?? 0) > 1
  // Listening: the word stays blanked, so it isn't read before it is recognised.
  const hint =
    !shown && !typing && severalMeanings && word.sentence
      ? direction === 'listening'
        ? gap(word.sentence, form)
        : word.sentence
      : undefined
  // The server builds the sentence from these, so its audio and its text are asked the same way.
  // A verb card asks one subject; the preposition drill picks a preposition for each card.
  const subject = word.subject ? `&subject=${word.subject}` : ''
  const gender = word.gender ? `&gender=${word.gender}` : ''
  const frame = preposition ? `&frame=${encodeURIComponent(word.frame!)}` : ''
  const drillQuery = `${subject}${gender}${frame}`
  async function loadDrillSentence() {
    const response = await callApi(`/words/${word.id}/drill-sentence?direction=${direction}${drillQuery}`)
    if (!response.ok) {
      throw new Error(`Translating the sentence failed: API returned ${response.status}`)
    }
    setDrillSentence({ card: word, ...(await response.json()) })
  }
  // A case drill speaks its whole sentence; the word's own audio is only the dictionary form.
  // A declension card has no sentence, so it plays the word.
  const playButton = grammar !== 'numeral' && (declension ? word.hasAudio : drill || word.hasAudio) && (
    <Button
      variant="subtle"
      onClick={() => run('Playing audio', () => playAudio(word, drill && !declension ? `drill-audio?direction=${direction}${drillQuery}` : 'audio'))}
    >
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
      {groupPicker}
      {directionPicker}
      <Group>
        <Button variant="subtle" size="compact-sm" disabled={saving || index === 0} onClick={() => move(-1)}>
          Previous
        </Button>
        <Text size="sm" c="dimmed">
          {cards.length} left in this round
        </Text>
        <Button variant="subtle" size="compact-sm" disabled={saving || index === cards.length - 1} onClick={() => move(1)}>
          Next
        </Button>
      </Group>
      {typing && shown && (
        <Text c="dimmed" ta="center" maw="100%" style={{ overflowWrap: 'anywhere' }}>
          {word.translation}
        </Text>
      )}
      {gapped && !shown && (
        <Stack align="center" gap={4}>
          <Text lang="uk" ta="center" ff="heading" size="xl" maw="100%" style={{ overflowWrap: 'anywhere' }}>
            {gapped}
          </Text>
          <Text c="dimmed" ta="center" maw="100%" style={{ overflowWrap: 'anywhere' }}>
            {word.translation}
          </Text>
        </Stack>
      )}
      {!heardOnly && !(gapped && !shown) && (
        <Text
          ff="heading"
          fz="clamp(2.75rem, 12vw, 4.75rem)"
          lh={1.15}
          ta="center"
          maw="100%"
          style={{ overflowWrap: 'anywhere' }}
          lang={typing && !shown ? 'en' : 'uk'}
        >
          {typing && !shown ? word.translation : answers ? `${declension ? `${lemma}: ` : ''}${answers.join(' / ')}` : (word.stressed ?? word.ukrainian)}
        </Text>
      )}
      {hint && (
        <Text lang="uk" ta="center" ff="heading" size="xl" maw="100%" style={{ overflowWrap: 'anywhere' }}>
          {hint}
        </Text>
      )}
      {!typing && playButton}
      {!shown &&
        (declension ? (
          <Group justify="center">
            {['I', 'II', 'III', 'IV'].map((group) => (
              <Button
                key={group}
                variant="default"
                onClick={() => {
                  setTyped(group)
                  setShown(true)
                }}
              >
                {group}
              </Button>
            ))}
            <Button variant="subtle" disabled={hints > 0} onClick={() => setHints(1)}>
              Hint
            </Button>
          </Group>
        ) : typing ? (
          <form
            onSubmit={(e) => {
              e.preventDefault()
              if (typed.trim()) {
                setShown(true)
                // Numbers and aspect pairs make no sentence.
                if (drill && drill !== 'numeral' && drill !== 'aspect') {
                  void run('Translating the sentence', loadDrillSentence)
                }
              }
            }}
          >
            <Group>
              <TextInput
                key={word.id}
                aria-label="Ukrainian word"
                placeholder={
                  tense === 'aspect'
                    ? 'Partner verb'
                    : drill === 'numeral' || preposition
                    ? 'Noun form'
                    : possessive
                    ? 'мій, моя or моє'
                    : adjective
                    ? 'Adjective form'
                    : drill
                    ? `${drill[0].toUpperCase()}${drill.slice(1)}${plural ? ' plural' : ''} form`
                    : 'Type it in Ukrainian'
                }
                lang="uk"
                autoFocus={focusPrompt}
                autoComplete="off"
                value={typed}
                onChange={(e) => setTyped(e.currentTarget.value)}
              />
              <Button type="submit">Check</Button>
              {rules && (
                <Button variant="default" disabled={hints > letters.length} onClick={() => setHints(hints + 1)}>
                  Hint
                </Button>
              )}
            </Group>
          </form>
        ) : (
          <Button key={word.id} autoFocus={focusPrompt} onClick={() => setShown(true)}>
            Show translation
          </Button>
        ))}
      {!shown && rules && hints > 0 && (
        <Stack gap="xs" maw="100%">
          {hints > 1 && (
            <Text lang="uk" role="status" ta="center" ff="heading" size="xl">
              {letters.slice(0, hints - 1)}…
            </Text>
          )}
          {rules}
        </Stack>
      )}
      {shown && (
        <>
          {typing ? (
            <>
              <Text c={correct ? 'green' : 'red'} role="status" ta="center" maw="100%" style={{ overflowWrap: 'anywhere' }}>
                {correct ? 'Correct' : `Wrong, you ${declension ? 'picked' : 'typed'}: ${typed}`}
              </Text>
              {!drill && normalize(expected) !== normalize(word.ukrainian) && (
                <Text ta="center" maw="100%" style={{ overflowWrap: 'anywhere' }}>
                  In this sentence: <span lang="uk">{expected}</span>
                </Text>
              )}
              {drillSentence?.card === word && (
                <Stack align="center" gap={4} maw="100%">
                  <Text lang="uk" ta="center" ff="heading" size="xl" style={{ overflowWrap: 'anywhere' }}>
                    {drillSentence.sentence}
                  </Text>
                  <Text c="dimmed" ta="center" style={{ overflowWrap: 'anywhere' }}>
                    {drillSentence.translation}
                  </Text>
                </Stack>
              )}
              {playButton}
            </>
          ) : (
            <Text size="lg" ta="center" maw="100%" style={{ overflowWrap: 'anywhere' }}>
              {word.translation}
            </Text>
          )}
          {!drill && word.sentence && (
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
            {!typing ? (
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
