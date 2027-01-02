import { useState } from 'react'
import { Accordion, List, SegmentedControl, Stack, Text } from '@mantine/core'
import Review, { type Props } from './Review.tsx'

// The usual ending of each gender's dictionary form, and the possessive that goes with it.
const rules = [
  ['Masculine: a consonant or -й, -о for people', 'мій', 'мій стіл, мій музей, мій батько'],
  ['Feminine: -а, -я, some a consonant', 'моя', 'моя книга, моя земля, моя ніч'],
  ['Neuter: -о, -е, -я', 'моє', 'моє вікно, моє море, моє життя'],
]

const declensions = [
  ['I', 'feminine, masculine and common in -а, -я', 'книга, земля, суддя'],
  ['II', 'masculine with a consonant or -о; neuter in -о, -е, -я', 'стіл, батько, вікно, море, життя'],
  ['III', 'feminine with a consonant; мати', 'ніч, сіль, радість'],
  ['IV', 'neuter in -а, -я that gains -ат-, -ят- or -ен-', 'лоша → лошати, теля → теляти, ім’я → імені'],
]

const drillKey = 'genderDrill'

export default function Gender(props: Omit<Props, 'grammar' | 'plural' | 'tense' | 'adjective' | 'preposition' | 'possessive' | 'declension'>) {
  const [declension, setDeclension] = useState(() => localStorage.getItem(drillKey) === 'declension')
  const genderTable = (
    <>
      <List spacing={4}>
        {rules.map(([ending, possessive, examples]) => (
          <List.Item key={possessive}>
            {ending}: <span lang="uk">{possessive}</span> (<span lang="uk">{examples}</span>)
          </List.Item>
        ))}
      </List>
      <Text>
        Words for men are masculine even in -а (<span lang="uk">мій тато</span>). A final <span lang="uk">-ь</span> can be
        either: <span lang="uk">мій день</span>, <span lang="uk">моя сіль</span>.
      </Text>
    </>
  )

  const table = declension ? (
    <List spacing={4}>
      {declensions.map(([group, nouns, examples]) => (
        <List.Item key={group}>
          {group}: {nouns} (<span lang="uk">{examples}</span>)
        </List.Item>
      ))}
    </List>
  ) : (
    genderTable
  )

  return (
    <Stack>
      <SegmentedControl
        aria-label="Gender or declension"
        data={[
          { value: 'gender', label: 'Gender' },
          { value: 'declension', label: 'Declension' },
        ]}
        value={declension ? 'declension' : 'gender'}
        onChange={(value) => {
          setDeclension(value === 'declension')
          localStorage.setItem(drillKey, value)
        }}
      />
      <Accordion variant="separated">
        <Accordion.Item value="lesson">
          <Accordion.Control>Lesson: {declension ? 'declension groups (відміни)' : 'gender (рід)'}</Accordion.Control>
          <Accordion.Panel>
            <Stack gap="xs">
              <Text>
                {declension
                  ? 'The declension group decides which endings a noun takes.'
                  : 'Every noun has a gender, and the words around it agree.'}
              </Text>
              {table}
            </Stack>
          </Accordion.Panel>
        </Accordion.Item>
      </Accordion>
      <Review key={String(declension)} {...props} possessive={!declension} declension={declension} rules={table} />
    </Stack>
  )
}
