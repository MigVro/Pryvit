import { useState } from 'react'
import { Accordion, List, Select, Stack, Text } from '@mantine/core'
import Review, { type Props } from './Review.tsx'

// Endings by gender: hard stems (новий) first, soft stems (синій) second.
const lessons = {
  nominative: {
    title: 'the nominative (називний відмінок)',
    rules: [
      ['Masculine', '-ий, -ій', 'новий дім, синій стіл'],
      ['Neuter', '-е, -є', 'нове місто, синє небо'],
      ['Feminine', '-а, -я', 'нова книга, синя сукня'],
      ['Plural', '-і', 'нові речі, сині очі'],
    ],
  },
  genitive: {
    title: 'the genitive (родовий відмінок)',
    rules: [
      ['Masculine', '-ого, -ього', 'нового дому, синього стола'],
      ['Neuter', '-ого, -ього', 'нового міста, синього неба'],
      ['Feminine', '-ої, -ьої', 'нової книги, синьої сукні'],
      ['Plural', '-их, -іх', 'нових речей, синіх очей'],
    ],
  },
  dative: {
    title: 'the dative (давальний відмінок)',
    rules: [
      ['Masculine', '-ому, -ьому', 'новому дому, синьому столу'],
      ['Neuter', '-ому, -ьому', 'новому місту, синьому небу'],
      ['Feminine', '-ій', 'новій книзі, синій сукні'],
      ['Plural', '-им, -ім', 'новим речам, синім очам'],
    ],
  },
  accusative: {
    title: 'the accusative (знахідний відмінок) of things',
    rules: [
      ['Masculine', '-ий, -ій, like the nominative', 'новий дім, синій стіл'],
      ['Neuter', '-е, -є, like the nominative', 'нове місто, синє небо'],
      ['Feminine', '-у, -ю', 'нову книгу, синю сукню'],
      ['Plural', '-і, like the nominative', 'нові речі, сині очі'],
    ],
  },
  instrumental: {
    title: 'the instrumental (орудний відмінок)',
    rules: [
      ['Masculine', '-им, -ім', 'новим домом, синім столом'],
      ['Neuter', '-им, -ім', 'новим містом, синім небом'],
      ['Feminine', '-ою, -ьою', 'новою книгою, синьою сукнею'],
      ['Plural', '-ими, -іми', 'новими речами, синіми очима'],
    ],
  },
  locative: {
    title: 'the locative (місцевий відмінок)',
    rules: [
      ['Masculine', '-ому or -ім, -ьому or -ім', 'в новому домі, на синьому столі'],
      ['Neuter', '-ому or -ім, -ьому or -ім', 'в новому місті, на синьому небі'],
      ['Feminine', '-ій', 'в новій книзі, в синій сукні'],
      ['Plural', '-их, -іх', 'в нових речах, в синіх очах'],
    ],
  },
}

const caseKey = 'adjectiveCase'

export default function Adjectives(props: Omit<Props, 'grammar' | 'plural' | 'tense' | 'adjective'>) {
  const [chosen, setChosen] = useState<keyof typeof lessons>(() => {
    const stored = localStorage.getItem(caseKey)
    return stored && stored in lessons ? (stored as keyof typeof lessons) : 'accusative'
  })
  const lesson = lessons[chosen]
  const rules = (
    <List spacing={4}>
      {lesson.rules.map(([gender, ending, examples]) => (
        <List.Item key={gender}>
          {gender}: {ending} (<span lang="uk">{examples}</span>)
        </List.Item>
      ))}
    </List>
  )

  return (
    <Stack>
      <Select
        aria-label="Case to drill"
        allowDeselect={false}
        data={Object.keys(lessons).map((value) => ({ value, label: value[0].toUpperCase() + value.slice(1) }))}
        value={chosen}
        onChange={(value) => {
          setChosen(value as keyof typeof lessons)
          localStorage.setItem(caseKey, value!)
        }}
      />
      <Accordion variant="separated">
        <Accordion.Item value="lesson">
          <Accordion.Control>Lesson: {lesson.title}</Accordion.Control>
          <Accordion.Panel>
            <Stack gap="xs">
              <Text>An adjective takes the gender, number and case of its noun.</Text>
              {rules}
            </Stack>
          </Accordion.Panel>
        </Accordion.Item>
      </Accordion>
      <Review key={chosen} {...props} adjective={chosen} rules={rules} />
    </Stack>
  )
}
