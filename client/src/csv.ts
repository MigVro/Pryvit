import Papa from 'papaparse'

export type FileWord = { ukrainian: string; translation: string | null; groups: string[] }

// The server's limits, checked here to name the row.
const maxTextLength = 200
const maxGroupNameLength = 50
const columns = ['ukrainian', 'translation', 'groups']

export function toCsv(words: FileWord[]) {
  // shortcut: a group name containing ";" comes back as two groups; escape it if such names are ever used.
  const rows = words.map((word) => [word.ukrainian, word.translation ?? '', word.groups.join(';')])
  // escapeFormulae: a spreadsheet must not run a cell. The BOM makes Excel read the file as UTF-8.
  return `\uFEFF${Papa.unparse({ fields: columns, data: rows }, { escapeFormulae: true })}`
}

// Takes the export, or any list with a word per line: the header, translation and groups are optional.
export function fromCsv(text: string): FileWord[] {
  if (text.includes('\uFFFD')) {
    throw new Error('The file is not UTF-8. In Excel, save it as "CSV UTF-8".')
  }
  const { data } = Papa.parse<string[]>(text.replace(/^\uFEFF/, ''), {
    skipEmptyLines: 'greedy',
    delimitersToGuess: [',', '\t', ';'],
  })
  const words: FileWord[] = []
  data.forEach(([first = '', second = '', third = ''], index) => {
    const ukrainian = first.trim()
    if (!ukrainian || (index === 0 && ukrainian.toLowerCase() === columns[0])) {
      return
    }
    const translation = second.trim() || null
    const groups = third
      .split(';')
      .map((group) => group.trim())
      .filter(Boolean)
    if (ukrainian.length > maxTextLength || (translation?.length ?? 0) > maxTextLength) {
      throw new Error(`Row ${index + 1}: a word or translation is longer than ${maxTextLength} characters.`)
    }
    if (groups.some((group) => group.length > maxGroupNameLength)) {
      throw new Error(`Row ${index + 1}: a group name is longer than ${maxGroupNameLength} characters.`)
    }
    words.push({ ukrainian, translation, groups })
  })
  return words
}
