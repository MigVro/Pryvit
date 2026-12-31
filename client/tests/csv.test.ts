import test from 'node:test'
import assert from 'node:assert/strict'
import { fromCsv, toCsv } from '../src/csv.ts'

test('an exported file reads back the same', () => {
  const words = [
    { ukrainian: 'кіт', translation: 'cat, "tomcat"', groups: ['Animals', 'Food 2. Accusative, Case'] },
    { ukrainian: "п'ять", translation: null, groups: [] },
  ]
  assert.deepEqual(fromCsv(toCsv(words)), words)
})

test('a plain list, semicolons from Excel and blank rows are read', () => {
  assert.deepEqual(
    fromCsv('мама\r\n\r\n тато \r\n').map((word) => word.ukrainian),
    ['мама', 'тато'],
  )
  assert.deepEqual(fromCsv('ukrainian;translation;groups\nкіт;cat;"A;B"\n;;\n'), [
    { ukrainian: 'кіт', translation: 'cat', groups: ['A', 'B'] },
  ])
})

test('a bad file is refused with the row', () => {
  assert.throws(() => fromCsv(`кіт\n${'а'.repeat(201)}`), /Row 2/)
  assert.throws(() => fromCsv('\uFFFD\uFFFD'), /UTF-8/)
})
