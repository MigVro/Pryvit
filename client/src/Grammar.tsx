import { useState } from 'react'
import { Accordion, List, SegmentedControl, Select, Stack, Text } from '@mantine/core'
import Adjectives from './Adjectives.tsx'
import Gender from './Gender.tsx'
import Prepositions from './Prepositions.tsx'
import Pronouns from './Pronouns.tsx'
import Review, { type Props } from './Review.tsx'

// In the order of the dropdown.
const lessons = {
  // Drilled in the plural only: the singular is the word itself.
  nominative: {
    title: 'the nominative (називний відмінок)',
    use: (
      <>
        It is the dictionary form, used for the subject (<span lang="uk">столи стоять тут</span>) and after{' '}
        <span lang="uk">це</span> (<span lang="uk">це книги</span>).
      </>
    ),
    rules: [
      ['Feminine or masculine in -а, -я', '-и, -і, -ї', 'книга → книги, земля → землі, мрія → мрії'],
      ['Masculine ending in a consonant or -о', '-и', 'стіл → столи, парк → парки, батько → батьки'],
      ['Masculine, soft ending or -й', '-і, -ї', 'вчитель → вчителі, музей → музеї'],
      ['Feminine ending in a consonant', '-і', 'ніч → ночі, подорож → подорожі'],
      ['Neuter', '-а, -я', 'вікно → вікна, море → моря'],
    ],
    note: (
      <>
        The stem vowel can change (<span lang="uk">кінь → коні</span>), and a few plurals are irregular:{' '}
        <span lang="uk">людина → люди, дитина → діти, око → очі</span>.
      </>
    ),
  },
  genitive: {
    title: 'the genitive (родовий відмінок)',
    use: (
      <>
        It means “of”: whose (<span lang="uk">кімната сестри</span>), how much of what (<span lang="uk">чашка чаю</span>
        ) and what is missing (<span lang="uk">я не маю часу</span>). It follows{' '}
        <span lang="uk">без, для, від, до, з</span> (from), <span lang="uk">біля, після</span>.
      </>
    ),
    rules: [
      ['Feminine or masculine in -а, -я', '-и, -і, -ї', 'сестра → сестри, земля → землі, надія → надії'],
      ['Feminine ending in a consonant', '-і', 'ніч → ночі'],
      ['Neuter', '-а, -я', 'вікно → вікна, море → моря'],
      ['Masculine, alive', '-а, -я', 'брат → брата, вчитель → вчителя'],
      ['Masculine, countable things', '-а, -я', 'зуб → зуба, метр → метра'],
      ['Masculine substances, feelings, weather, ideas', '-у, -ю', 'цукор → цукру, сміх → сміху, дощ → дощу'],
    ],
    note: (
      <>
        The stem vowel can change or drop: <span lang="uk">кіт → кота, цукор → цукру</span>. Meaning can pick the
        ending: <span lang="uk">акта</span> (a document), <span lang="uk">акту</span> (an action).
      </>
    ),
  },
  dative: {
    title: 'the dative (давальний відмінок)',
    use: (
      <>
        It marks to or for whom: (<span lang="uk">я дзвоню мамі</span>), also after{' '}
        <span lang="uk">допомагати, відповідати, завдяки</span>, and for age (
        <span lang="uk">братові десять років</span>).
      </>
    ),
    rules: [
      ['Feminine or masculine in -а, -я', '-і, -ї', 'мама → мамі, дочка → дочці, подруга → подрузі'],
      ['Feminine ending in a consonant', '-і', 'ніч → ночі'],
      ['Masculine, alive', '-ові, -еві (or -у, -ю)', 'брат → братові, вчитель → вчителеві'],
      ['Masculine, not alive', '-у, -ю (or -ові, -еві)', 'стадіон → стадіону, готель → готелю'],
      ['Neuter', '-у, -ю', 'місто → місту, море → морю'],
    ],
    note: (
      <>
        As in the locative, <span lang="uk">к, г, х</span> become <span lang="uk">ц, з, с</span> before{' '}
        <span lang="uk">-і</span>. Many nouns have more than one correct form; the drill accepts each.
      </>
    ),
  },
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
  instrumental: {
    title: 'the instrumental (орудний відмінок)',
    use: (
      <>
        It names the tool or means, without a preposition (<span lang="uk">писати ручкою</span>), means “with” after{' '}
        <span lang="uk">з</span> (<span lang="uk">чай з лимоном</span>), and follows{' '}
        <span lang="uk">пишатися, цікавитися, перед</span>.
      </>
    ),
    rules: [
      ['Feminine or masculine in -а, -я', '-ою, -ею, -єю', 'кава → кавою, земля → землею, мрія → мрією'],
      ['Feminine ending in a consonant', '-ю, often doubling it', 'ніч → ніччю, сіль → сіллю'],
      ['Masculine', '-ом, -ем, -єм', 'брат → братом, вчитель → вчителем, музей → музеєм'],
      ['Neuter', '-ом, -ем, -ям', 'вікно → вікном, море → морем, життя → життям'],
    ],
    note: (
      <>
        The stem vowel can change: <span lang="uk">кіт → котом, лід → льодом</span>.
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
  vocative: {
    title: 'the vocative (кличний відмінок)',
    use: (
      <>
        It addresses someone directly: <span lang="uk">мамо, привіт!</span>
      </>
    ),
    rules: [
      ['Words in -а', '-о', 'мама → мамо, сестра → сестро'],
      ['Words in -я', '-е, -є', 'земля → земле, мрія → мріє'],
      ['Affectionate words in -я', '-ю', 'бабуся → бабусю'],
      ['Feminine ending in a consonant', '-е', 'ніч → ноче'],
      ['Masculine ending in a consonant', '-е', 'брат → брате, пан → пане'],
      ['Masculine in -ко, -ик, and a few others', '-у', 'батько → батьку, син → сину'],
      ['Masculine, soft ending, -й or many in -р', '-ю', 'вчитель → вчителю, лікар → лікарю'],
      ['Neuter', 'unchanged', 'вікно → вікно, море → море'],
    ],
    note: (
      <>
        Some consonants change before <span lang="uk">-е</span>: <span lang="uk">друг → друже, чоловік → чоловіче</span>.
      </>
    ),
  },
  numeral: {
    title: 'numbers (числівники)',
    use: 'The last digits of a number decide the form of the noun after it.',
    rules: [
      ['1, 21, 31… but not 11', 'the dictionary form', '1 книга, 21 стіл'],
      ['2–4, 22–24… but not 12–14', 'the nominative plural', '2 столи, 3 книги, 24 вікна'],
      ['All others', 'the genitive plural', '5 книг, 11 столів, 100 вікон'],
    ],
    note: (
      <>
        <span lang="uk">Один</span> and <span lang="uk">два</span> agree in gender:{' '}
        <span lang="uk">одна книга, два столи, дві книги</span>. Nouns in <span lang="uk">-анин, -янин</span> and like{' '}
        <span lang="uk">ім’я</span> differ after 2–4, so they aren’t drilled.
      </>
    ),
  },
}

// The plural endings; what each case is used for doesn't change.
const pluralLessons = {
  genitive: {
    rules: [
      ['Feminine in -а, neuter in -о', 'no ending', 'книга → книг, школа → шкіл, вікно → вікон'],
      ['Masculine', '-ів, -їв', 'стіл → столів, брат → братів, музей → музеїв'],
      ['Neuter in -е', '-ів', 'море → морів, поле → полів'],
      ['Feminine in -я, neuter in -ння', 'soft ending or -й', 'земля → земель, мрія → мрій, питання → питань'],
      ['Feminine ending in a consonant, some soft masculines', '-ей', 'ніч → ночей, кінь → коней, гість → гостей'],
    ],
    note: (
      <>
        Without an ending, a vowel may appear or change: <span lang="uk">сестра → сестер, книжка → книжок, нога → ніг</span>.
      </>
    ),
  },
  dative: {
    rules: [
      ['Hard stem', '-ам', 'книга → книгам, стіл → столам, вікно → вікнам'],
      ['Soft stem or -й', '-ям', 'земля → землям, вчитель → вчителям, музей → музеям'],
      ['After ж, ч, ш, щ', '-ам', 'ніч → ночам, миша → мишам'],
    ],
    note: (
      <>
        All genders share these endings. Irregular: <span lang="uk">людина → людям, дитина → дітям</span>.
      </>
    ),
  },
  accusative: {
    rules: [
      ['Not alive', 'like the nominative', 'стіл → столи, книга → книги, вікно → вікна'],
      ['People', 'like the genitive', 'брат → братів, сестра → сестер, вчитель → вчителів'],
      ['Animals', 'either one', 'кіт → коти or котів, кінь → коні or коней'],
    ],
    note: <>Whether the noun is alive decides the ending, in every gender.</>,
  },
  instrumental: {
    rules: [
      ['Hard stem', '-ами', 'книга → книгами, стіл → столами, вікно → вікнами'],
      ['Soft stem or -й', '-ями', 'земля → землями, вчитель → вчителями, музей → музеями'],
      ['After ж, ч, ш, щ', '-ами', 'ніч → ночами, миша → мишами'],
      ['A few words', '-ьми', 'людина → людьми, дитина → дітьми, кінь → кіньми (or конями)'],
    ],
    note: <>All genders share these endings.</>,
  },
  locative: {
    rules: [
      ['Hard stem', '-ах', 'книга → книгах, стіл → столах, вікно → вікнах'],
      ['Soft stem or -й', '-ях', 'земля → землях, море → морях, музей → музеях'],
      ['After ж, ч, ш, щ', '-ах', 'ніч → ночах, миша → мишах'],
    ],
    note: (
      <>
        Unlike the singular, <span lang="uk">к, г, х</span> don’t change: <span lang="uk">рука → руках, нога → ногах</span>.
      </>
    ),
  },
  vocative: {
    rules: [['All nouns', 'like the nominative', 'брат → брати, сестра → сестри, друг → друзі']],
    note: (
      <>
        Only the singular has its own vocative ending.
      </>
    ),
  },
}

const caseKey = 'grammarCase'
const numberKey = 'grammarNumber'

const partKey = 'grammarPart'

export default function Grammar(props: Omit<Props, 'grammar' | 'plural' | 'tense' | 'adjective' | 'preposition' | 'possessive' | 'declension'>) {
  const [part, setPart] = useState(() => localStorage.getItem(partKey) ?? 'nouns')

  return (
    <Stack>
      <SegmentedControl
        aria-label="Part of speech to drill"
        data={[
          { value: 'nouns', label: 'Nouns' },
          { value: 'adjectives', label: 'Adjectives' },
          { value: 'prepositions', label: 'Prepositions' },
          { value: 'pronouns', label: 'Pronouns' },
          { value: 'gender', label: 'Gender' },
        ]}
        value={part}
        onChange={(value) => {
          setPart(value)
          localStorage.setItem(partKey, value)
        }}
      />
      {part === 'adjectives' ? (
        <Adjectives {...props} />
      ) : part === 'pronouns' ? (
        <Pronouns {...props} />
      ) : part === 'gender' ? (
        <Gender {...props} />
      ) : part === 'prepositions' ? (
        <Prepositions {...props} />
      ) : (
        <Nouns {...props} />
      )}
    </Stack>
  )
}

function Nouns(props: Omit<Props, 'grammar' | 'plural' | 'tense' | 'adjective'>) {
  const [plural, setPlural] = useState(() => localStorage.getItem(numberKey) === 'plural')
  const [chosen, setGrammar] = useState<keyof typeof lessons>(() => {
    const stored = localStorage.getItem(caseKey)
    return stored && stored in lessons ? (stored as keyof typeof lessons) : 'accusative'
  })
  const grammar = chosen === 'nominative' && !plural ? 'accusative' : chosen
  // The number decides between singular and plural, so there is nothing to switch.
  const numbers = grammar === 'numeral'
  const lesson =
    plural && grammar !== 'nominative' && grammar !== 'numeral'
      ? { ...lessons[grammar], ...pluralLessons[grammar] }
      : lessons[grammar]
  const rules = (
    <>
      <List spacing={4}>
        {lesson.rules.map(([noun, ending, examples]) => (
          <List.Item key={noun}>
            {noun}: {ending} (<span lang="uk">{examples}</span>)
          </List.Item>
        ))}
      </List>
      <Text>{lesson.note}</Text>
    </>
  )

  return (
    <Stack>
      {!numbers && (
        <SegmentedControl
          aria-label="Number to drill"
          data={[
            { value: 'singular', label: 'Singular' },
            { value: 'plural', label: 'Plural' },
          ]}
          value={plural ? 'plural' : 'singular'}
          onChange={(value) => {
            setPlural(value === 'plural')
            localStorage.setItem(numberKey, value)
          }}
        />
      )}
      <Select
        aria-label="Case to drill"
        allowDeselect={false}
        data={Object.keys(lessons)
          .filter((value) => plural || value !== 'nominative')
          .map((value) => ({ value, label: value === 'numeral' ? 'Numbers' : value[0].toUpperCase() + value.slice(1) }))}
        value={grammar}
        onChange={(value) => {
          setGrammar(value as keyof typeof lessons)
          localStorage.setItem(caseKey, value!)
        }}
      />
      <Accordion variant="separated">
        <Accordion.Item value="lesson">
          <Accordion.Control>
            Lesson: {lesson.title}
            {!numbers && `, ${plural ? 'plural' : 'singular'}`}
          </Accordion.Control>
          <Accordion.Panel>
            <Stack gap="xs">
              <Text>{lesson.use}</Text>
              {rules}
            </Stack>
          </Accordion.Panel>
        </Accordion.Item>
      </Accordion>
      <Review key={`${grammar} ${plural}`} {...props} grammar={grammar} plural={!numbers && plural} rules={rules} />
    </Stack>
  )
}
