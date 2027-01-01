import { Accordion, List, Stack, Text } from '@mantine/core'
import Review, { type Props } from './Review.tsx'

// The drill's prepositions by the case they call for; the API holds the same list.
const rules = [
  ['Genitive', 'без, для, до, біля, після', 'без книги, біля вікна'],
  ['Dative', 'завдяки, всупереч', 'завдяки другові, всупереч дощу'],
  ['Accusative', 'про, через, на (where to)', 'про книгу, кладу на стіл'],
  ['Instrumental', 'над, під, перед, за', 'над столом, за вікном'],
  ['Locative', 'на (where), при', 'лежить на столі, при школі'],
]

export default function Prepositions(props: Omit<Props, 'grammar' | 'plural' | 'tense' | 'adjective' | 'preposition'>) {
  const table = (
    <List spacing={4}>
      {rules.map(([grammaticalCase, prepositions, examples]) => (
        <List.Item key={grammaticalCase}>
          {grammaticalCase}: <span lang="uk">{prepositions}</span> (<span lang="uk">{examples}</span>)
        </List.Item>
      ))}
    </List>
  )

  return (
    <Stack>
      <Accordion variant="separated">
        <Accordion.Item value="lesson">
          <Accordion.Control>Lesson: prepositions (прийменники)</Accordion.Control>
          <Accordion.Panel>
            <Stack gap="xs">
              <Text>A preposition decides the case of the noun after it.</Text>
              {table}
            </Stack>
          </Accordion.Panel>
        </Accordion.Item>
      </Accordion>
      <Review {...props} preposition rules={table} />
    </Stack>
  )
}
