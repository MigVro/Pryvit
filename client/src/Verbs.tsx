import { useState } from 'react'
import { Accordion, List, SegmentedControl, Stack, Text } from '@mantine/core'
import Review, { type Props } from './Review.tsx'

const lessons = {
  present: {
    title: 'the present (теперішній час)',
    use: 'Only imperfective verbs have one; a perfective verb is a finished action.',
    rules: [
      ['First conjugation', '-ю, -єш, -є, -ємо, -єте, -ють', 'читати → читаю, читаєш, читають'],
      ['Second conjugation', '-ю or -у, -иш, -ить, -имо, -ите, -ять or -ать', 'говорити → говорю, говориш, говорять'],
      ['Verbs in -увати', '-ую, -уєш', 'малювати → малюю, малюєш'],
      ['Verbs in -ся', 'the same endings, then -ся', 'дивитися → дивлюся, дивишся, дивиться'],
    ],
    note: (
      <>
        In the <span lang="uk">я</span> form some consonants change:{' '}
        <span lang="uk">любити → люблю, ходити → ходжу, платити → плачу, просити → прошу</span>. For{' '}
        <span lang="uk">бути</span> every person takes <span lang="uk">є</span>.
      </>
    ),
  },
  past: {
    title: 'the past (минулий час)',
    use: 'The ending follows gender and number, not the person.',
    rules: [
      ['Masculine', '-в', 'читати → він читав'],
      ['Feminine', '-ла', 'читати → вона читала'],
      ['Neuter', '-ло', 'читати → воно читало'],
      ['Plural', '-ли', 'читати → вони читали'],
    ],
    note: (
      <>
        Some masculines have no <span lang="uk">-в</span>: <span lang="uk">могти → міг, нести → ніс</span>. Verbs in{' '}
        <span lang="uk">-ся</span> keep it: <span lang="uk">дивився, дивилася</span>.
      </>
    ),
  },
  future: {
    title: 'the future (майбутній час)',
    use: 'How it is formed depends on the aspect.',
    rules: [
      ['Imperfective, two words', 'буду, будеш, буде, будемо, будете, будуть + infinitive', 'читати → я буду читати'],
      ['Imperfective, one word', '-му, -меш, -ме, -мемо, -мете, -муть after the infinitive', 'читати → читатиму'],
      ['Perfective', 'the present endings', 'прочитати → прочитаю, прочитаєш'],
    ],
    note: <>Both imperfective forms mean the same, and the drill accepts either.</>,
  },
  aspect: {
    title: 'aspect (вид дієслова)',
    use: 'Most verbs come in pairs: the imperfective for a process or habit, the perfective for a finished result.',
    rules: [
      ['A prefix makes it perfective', 'по-, на-, про-, з-, с-', 'читати → прочитати, писати → написати'],
      ['The suffix changes', '-увати, -ати, -яти for the imperfective', 'купити → купувати, дати → давати'],
      ['A different word', 'learn these by heart', 'брати → взяти, говорити → сказати'],
    ],
    note: <>A prefix can also change the meaning, so the drill asks only for the partners the dictionary lists.</>,
  },
}

const tenseKey = 'verbTense'

export default function Verbs(props: Omit<Props, 'grammar' | 'plural' | 'tense'>) {
  const [tense, setTense] = useState<keyof typeof lessons>(() => {
    const stored = localStorage.getItem(tenseKey)
    return stored && stored in lessons ? (stored as keyof typeof lessons) : 'present'
  })
  const lesson = lessons[tense]
  const rules = (
    <>
      <List spacing={4}>
        {lesson.rules.map(([verb, ending, examples]) => (
          <List.Item key={verb}>
            {verb}: {ending} (<span lang="uk">{examples}</span>)
          </List.Item>
        ))}
      </List>
      <Text>{lesson.note}</Text>
    </>
  )

  return (
    <Stack>
      <SegmentedControl
        aria-label="Verb drill"
        data={[
          { value: 'present', label: 'Present' },
          { value: 'past', label: 'Past' },
          { value: 'future', label: 'Future' },
          { value: 'aspect', label: 'Aspect' },
        ]}
        value={tense}
        onChange={(value) => {
          setTense(value as keyof typeof lessons)
          localStorage.setItem(tenseKey, value)
        }}
      />
      <Accordion variant="separated">
        <Accordion.Item value="lesson">
          <Accordion.Control>Lesson: {lesson.title}</Accordion.Control>
          <Accordion.Panel>
            <Stack gap="xs">
              <Text>{lesson.use}</Text>
              {rules}
            </Stack>
          </Accordion.Panel>
        </Accordion.Item>
      </Accordion>
      <Review key={tense} {...props} tense={tense} rules={tense === 'aspect' ? undefined : rules} />
    </Stack>
  )
}
