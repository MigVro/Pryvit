import { Accordion, List, Stack, Text } from '@mantine/core'
import Review, { type Props } from './Review.tsx'

const rules = [
  ['Feminine or masculine in -а, -я', '-у, -ю', 'книга → книгу, земля → землю, собака → собаку'],
  ['Feminine ending in a consonant', 'unchanged', 'ніч → ніч'],
  ['Neuter', 'unchanged', 'вікно → вікно, море → море'],
  ['Masculine, not alive', 'unchanged', 'стіл → стіл; as a verb’s object many also take -а, -я: написати листа'],
  ['Other masculine, alive', '-а, -я', 'брат → брата, вчитель → вчителя, кіт → кота'],
]

export default function Grammar(props: Omit<Props, 'grammar'>) {
  return (
    <Stack>
      <Accordion variant="separated">
        <Accordion.Item value="accusative">
          <Accordion.Control>Lesson: the accusative (знахідний відмінок), singular</Accordion.Control>
          <Accordion.Panel>
            <Stack gap="xs">
              <Text>
                It marks the direct object (<span lang="uk">я читаю книгу</span>), follows{' '}
                <span lang="uk">про, за, через</span>, and follows <span lang="uk">в, на</span> for movement towards
                something (<span lang="uk">я йду в школу</span>).
              </Text>
              <List spacing={4}>
                {rules.map(([noun, ending, examples]) => (
                  <List.Item key={noun}>
                    {noun}: {ending} (<span lang="uk">{examples}</span>)
                  </List.Item>
                ))}
              </List>
              <Text>
                The stem vowel can change or drop: <span lang="uk">кінь → коня, пес → пса</span>.
              </Text>
            </Stack>
          </Accordion.Panel>
        </Accordion.Item>
      </Accordion>
      <Review {...props} grammar />
    </Stack>
  )
}
