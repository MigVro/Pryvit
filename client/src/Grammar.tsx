import { useState } from 'react'
import { Accordion, List, SegmentedControl, Stack, Text } from '@mantine/core'
import Review, { type Props } from './Review.tsx'

const lessons = {
  accusative: {
    title: 'the accusative (знахідний відмінок)',
    use: (
      <>
        It marks the direct object (<span lang="uk">я читаю книгу</span>), follows <span lang="uk">про, за, через</span>,
        and follows <span lang="uk">в, на</span> for movement towards something (<span lang="uk">я йду в школу</span>).
      </>
    ),
    rules: [
      ['Feminine or masculine in -а, -я', '-у, -ю', 'книга → книгу, земля → землю, собака → собаку'],
      ['Feminine ending in a consonant', 'unchanged', 'ніч → ніч'],
      ['Neuter', 'unchanged', 'вікно → вікно, море → море'],
      ['Masculine, not alive', 'unchanged', 'стіл → стіл; as a verb’s object some also take -а, -я: написати листа'],
      ['Other masculine, alive', '-а, -я', 'брат → брата, вчитель → вчителя, кіт → кота'],
    ],
    note: (
      <>
        The stem vowel can change or drop: <span lang="uk">кінь → коня, пес → пса</span>.
      </>
    ),
  },
  locative: {
    title: 'the locative (місцевий відмінок)',
    use: (
      <>
        It always follows a preposition, mostly <span lang="uk">в, у, на</span> for where something is (
        <span lang="uk">я в школі</span>; movement takes the accusative: <span lang="uk">я йду в школу</span>).
      </>
    ),
    rules: [
      ['Most nouns', '-і', 'школа → школі, вікно → вікні, море → морі, ніч → ночі'],
      ['Stem ending in a vowel sound', '-ї', 'музей → музеї, аудиторія → аудиторії'],
      ['-к, -г, -х before -і', '-ці, -зі, -сі', 'рука → руці, нога → нозі, муха → мусі'],
      ['Many masculines, often in -к', '-у, -ю', 'парк → парку, будинок → будинку, край → краю'],
      ['Masculine, mostly alive', '-ові, -еві', 'брат → братові, вчитель → вчителеві'],
    ],
    note: (
      <>
        The stem vowel can change: <span lang="uk">стіл → столі, кінь → коні</span>. Many nouns have more than one
        correct form; the drill accepts each.
      </>
    ),
  },
}

const caseKey = 'grammarCase'

export default function Grammar(props: Omit<Props, 'grammar'>) {
  const [grammar, setGrammar] = useState<keyof typeof lessons>(() =>
    localStorage.getItem(caseKey) === 'locative' ? 'locative' : 'accusative',
  )
  const lesson = lessons[grammar]

  return (
    <Stack>
      <SegmentedControl
        data={[
          { value: 'accusative', label: 'Accusative' },
          { value: 'locative', label: 'Locative' },
        ]}
        value={grammar}
        onChange={(value) => {
          setGrammar(value as keyof typeof lessons)
          localStorage.setItem(caseKey, value)
        }}
      />
      <Accordion variant="separated">
        <Accordion.Item value="lesson">
          <Accordion.Control>Lesson: {lesson.title}, singular</Accordion.Control>
          <Accordion.Panel>
            <Stack gap="xs">
              <Text>{lesson.use}</Text>
              <List spacing={4}>
                {lesson.rules.map(([noun, ending, examples]) => (
                  <List.Item key={noun}>
                    {noun}: {ending} (<span lang="uk">{examples}</span>)
                  </List.Item>
                ))}
              </List>
              <Text>{lesson.note}</Text>
            </Stack>
          </Accordion.Panel>
        </Accordion.Item>
      </Accordion>
      <Review key={grammar} {...props} grammar={grammar} />
    </Stack>
  )
}
