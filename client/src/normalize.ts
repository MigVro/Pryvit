// Ignores what a learner shouldn't be marked down for: case, stress marks, outer punctuation and apostrophe variants.
export function normalize(text: string) {
  return (
    text
      .normalize('NFD')
      // Only the stress accents: й and ї also decompose, and their marks must stay.
      .replace(/[\u0300\u0301]/g, '')
      .normalize('NFC')
      .replace(/['’‘ʼ`]/g, "'")
      .replace(/^[\s.,!?;:…]+|[\s.,!?;:…]+$/g, '')
      .toLocaleLowerCase('uk')
  )
}
