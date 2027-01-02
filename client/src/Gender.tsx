import { Accordion, List, Stack, Text } from '@mantine/core'
import Review, { type Props } from './Review.tsx'

// The usual ending of each gender's dictionary form, and the possessive that goes with it.
const rules = [
  ['Masculine: a consonant or -й, -о for people', 'мій', 'мій стіл, мій музей, мій батько'],
  ['Feminine: -а, -я, some a consonant', 'моя', 'моя книга, моя земля, моя ніч'],
  ['Neuter: -о, -е, -я', 'моє', 'моє вікно, моє море, моє життя'],
]

export default function Gender(props: Omit<Props, 'grammar' | 'plural' | 'tense' | 'adjective' | 'preposition' | 'possessive'>) {
  const table = (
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

  return (
    <Stack>
      <Accordion variant="separated">
        <Accordion.Item value="lesson">
          <Accordion.Control>Lesson: gender (рід)</Accordion.Control>
          <Accordion.Panel>
            <Stack gap="xs">
              <Text>Every noun has a gender, and the words around it agree.</Text>
              {table}
            </Stack>
          </Accordion.Panel>
        </Accordion.Item>
      </Accordion>
      <Review {...props} possessive rules={table} />
    </Stack>
  )
}
