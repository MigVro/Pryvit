import { useEffect, useState } from 'react'
import { Button, FileButton, Group, Stack, Text } from '@mantine/core'
import type { Word } from './App.tsx'
import { fromCsv, toCsv } from './csv.ts'

type Props = {
  callApi: (path: string, method?: string, body?: unknown) => Promise<Response>
  run: (description: string, action: () => Promise<void>) => Promise<void>
  words: Word[] | undefined
  onAdded: () => Promise<void>
}

// The server adds waiting words in batches, one a minute.
const refreshMs = 30_000

export default function ImportExport({ callApi, run, words, onAdded }: Props) {
  // undefined until the count loads.
  const [waiting, setWaiting] = useState<number>()
  const [message, setMessage] = useState<string>()
  const [busy, setBusy] = useState(false)

  async function send(description: string, path: string, method = 'GET', body?: unknown) {
    const response = await callApi(path, method, body)
    if (!response.ok) {
      throw new Error(`${description} failed: API returned ${response.status}`)
    }
    const result: { waiting: number; added: number; skipped: number } = await response.json()
    setWaiting(result.waiting)
    return result
  }

  // Again when the number of words changes: deleting all words deletes the waiting ones too.
  useEffect(() => {
    void run('Loading the import', async () => void (await send('Loading the import', '/imports')))
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [words?.length])

  // While words wait, the server keeps adding them, so the count and the list are fetched again.
  const isWaiting = !!waiting
  useEffect(() => {
    if (!isWaiting) {
      return
    }
    const timer = setInterval(
      () =>
        void run('Loading the import', async () => {
          await send('Loading the import', '/imports')
          await onAdded()
        }),
      refreshMs,
    )
    return () => clearInterval(timer)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [isWaiting])

  // One at a time: two uploads at once would store the same words twice.
  async function exclusive(description: string, action: () => Promise<void>) {
    setBusy(true)
    setMessage(undefined)
    try {
      await run(description, action)
    } finally {
      setBusy(false)
    }
  }

  async function upload(file: File) {
    const imported = fromCsv(await file.text())
    if (imported.length === 0) {
      throw new Error('There are no words in that file.')
    }
    const { added, skipped } = await send('The import', '/imports', 'POST', { words: imported })
    setMessage(`${added} waiting from this file, ${skipped} already in your list or waiting. Groups in the file were added to words you have.`)
    // The upload can add groups to existing words.
    await onAdded()
  }

  function download() {
    const url = URL.createObjectURL(new Blob([toCsv(words!)], { type: 'text/csv;charset=utf-8' }))
    const link = document.createElement('a')
    link.href = url
    link.download = 'pryvit-words.csv'
    link.click()
    URL.revokeObjectURL(url)
  }

  return (
    <Stack gap="xs">
      <Group gap="xs">
        <FileButton
          accept=".csv,.tsv,.txt,text/csv,text/plain"
          // Lets the same file be chosen again.
          inputProps={{ onClick: (e) => (e.currentTarget.value = '') }}
          onChange={(file) => file && void exclusive('Importing', () => upload(file))}
        >
          {(props) => (
            <Button {...props} variant="default" size="compact-sm" disabled={busy}>
              Import
            </Button>
          )}
        </FileButton>
        <Button variant="default" size="compact-sm" disabled={!words?.length} onClick={download}>
          Export
        </Button>
        {!!waiting && <Text size="sm">{waiting} waiting, added automatically</Text>}
      </Group>
      {message && (
        <Text size="sm" c="dimmed" role="status">
          {message}
        </Text>
      )}
    </Stack>
  )
}
