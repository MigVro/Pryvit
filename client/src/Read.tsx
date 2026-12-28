import { useState } from 'react'
import { Box, Stack, Text, Textarea, UnstyledButton } from '@mantine/core'
import type { Word } from './App.tsx'
import { normalize } from './normalize.ts'

type Props = {
  text: string
  onTextChange: (text: string) => void
  words: Word[] | undefined
  addWord: (ukrainian: string, sentence: string | null) => Promise<void>
  run: (description: string, action: () => Promise<void>) => Promise<void>
}

// Keeps п'ять and будь-який whole, which Intl.Segmenter doesn't; \p{M} keeps stress marks in the word.
const wordPattern = /[\p{L}\p{M}]+(?:['’‘ʼ`-][\p{L}\p{M}]+)*/gu
// shortcut: a hard-wrapped line or an abbreviation like "м. Київ" also ends a sentence; join lines if pasted PDFs need it.
const sentences = new Intl.Segmenter('uk', { granularity: 'sentence' })

export default function Read({ text, onTextChange, words, addWord, run }: Props) {
  // Normalized words whose add is in flight.
  const [adding, setAdding] = useState<string[]>([])
  const known = new Set(words?.map((word) => normalize(word.ukrainian)))

  async function add(word: string, sentence: string | null) {
    const key = normalize(word)
    setAdding((current) => [...current, key])
    try {
      await addWord(word, sentence)
    } finally {
      setAdding((current) => current.filter((other) => other !== key))
    }
  }

  return (
    <Stack>
      <Textarea
        label="Ukrainian text"
        placeholder="Paste a text, then tap the words you don't know"
        lang="uk"
        autosize
        minRows={3}
        maxRows={8}
        value={text}
        onChange={(e) => onTextChange(e.currentTarget.value)}
      />
      <Box lang="uk" fz="lg" lh={2} style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
        {Array.from(sentences.segment(text), ({ segment, index }) => {
          const matches = [...segment.matchAll(wordPattern)]
          // A one-word "sentence" says nothing about the word.
          const source = matches.length > 1 ? segment.trim() : null
          let end = 0
          return (
            <span key={index}>
              {matches.map((match, i) => {
                const before = segment.slice(end, match.index)
                end = match.index + match[0].length
                const [found] = match
                const key = normalize(found)
                // The capital that only starts the sentence is dropped; all-caps words keep theirs.
                const rest = found.slice(1)
                const word = i === 0 && rest === rest.toLocaleLowerCase('uk') ? found.toLocaleLowerCase('uk') : found
                return (
                  <span key={match.index}>
                    {before}
                    {known.has(key) ? (
                      <Text span inherit c="dimmed">
                        {found}
                      </Text>
                    ) : (
                      <UnstyledButton
                        fz="inherit"
                        lh="inherit"
                        disabled={adding.includes(key)}
                        opacity={adding.includes(key) ? 0.5 : 1}
                        aria-label={`Add ${word}`}
                        style={{ textDecoration: 'underline dotted', textUnderlineOffset: 4 }}
                        onClick={() => run('Adding a word', () => add(word, source))}
                      >
                        {found}
                      </UnstyledButton>
                    )}
                  </span>
                )
              })}
              {segment.slice(end)}
            </span>
          )
        })}
      </Box>
    </Stack>
  )
}
