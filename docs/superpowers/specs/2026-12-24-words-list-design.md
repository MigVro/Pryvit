# Words list for phones

## Intent
The four-column word table does not fit a phone. The demo should work on one.

## Scope
Only the `<Table>` block in `client/src/App.tsx` and its import. No new component or hook. The Add form, API and Review stay as they are.

## Approaches
- **One stacked list at every width (chosen):** one layout, no media queries; the desktop look changes too.
- **Table on desktop, list on phone:** desktop unchanged, but two copies of the rows or CSS reshaping.
- **Horizontal scroll:** smallest change, but Edit and Delete stay off screen until a swipe.

## Design
- A real `ul` with one `li` per word, divided by lines.
- Left: Ukrainian (`lang="uk"`), translation below it, dimmed. Right: Play, Edit, Delete.
- On a narrow screen the three buttons wrap, together, under the text. Long words break instead of overflowing.
- "Not ready yet" appears once per word, when it is not processed and the translation or audio is missing. An existing translation still shows.
- Edit row: the two inputs stacked, then Save and Cancel. Labels, placeholder, autofocus, Enter/Escape and the disabled Save rule stay.

## Check
`npm run build` and `npm run lint`. Look at about 320 px, 375 px and desktop with faked data: long unbroken word, long translation, unprocessed word, processed word without audio, row in edit mode. No automated test (no client test runner).
