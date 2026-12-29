import assert from 'node:assert/strict'
import { test } from 'node:test'
import { gap, normalize } from '../src/normalize.ts'

test('normalize forgives case, stress marks, outer punctuation and apostrophe variants', () => {
  assert.equal(normalize(' За\u0301мок! '), 'замок')
  assert.equal(normalize('П’ять'), normalize("п'ять"))
})

test('normalize keeps the letters that decompose like a stressed one', () => {
  assert.notEqual(normalize('мій'), normalize('міи'))
  assert.notEqual(normalize('їжа'), normalize('іжа'))
})

test('gap blanks every whole-word use of the form, in any case and apostrophe', () => {
  assert.equal(gap('Кіт бачить кіт.', 'кіт'), '_____ бачить _____.')
  assert.equal(gap('У мене п’ять яблук.', "п'ять"), 'У мене _____ яблук.')
  assert.equal(gap('Це (так).', '(так)'), 'Це _____.')
})

test('gap finds no word inside another', () => {
  assert.equal(gap('Моя кітка і кіт-воркіт.', 'кіт'), undefined)
})
