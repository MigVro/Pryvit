# Word-first Design Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Review is the first screen and the word is the one large element.

**Architecture:** Client only. The theme lives in `main.tsx`; screens change in place in `App.tsx` and `Review.tsx`, with no new components or hooks.

**Tech Stack:** React 19, Mantine 9, `@fontsource/arsenal`.

**Spec:** `docs/superpowers/specs/2026-12-24-word-first-design.md`

## Global Constraints

- Colours: plum `#5B2A86`, ink `#16202E`, muted `#4A5462`, green `#1F7A3D`, red `#B3261E`. All text and button colours reach 4.5:1 on white.
- Arsenal 400 and 700 for headings, the big slot and the example sentence. Body text keeps Mantine's default.
- One new dependency: `@fontsource/arsenal` (OFL-1.1).
- Out: phone table layout, dark mode, API or database changes, new components or hooks.
- The client has no test runner and none is added. Each task is verified with `npm run build && npm run lint` in `client` and the browser checks listed.

## Review Focus

- A 200-character entry: the big slot wraps without sideways scrolling.
- `м’ясо`, `замо́к`, `їжак`, `ґанок`: every mark renders in Arsenal.
- The word list fails to load: Review must not claim there are no words.
- Silent token fails with two requests in flight: one popup.
- Nothing due while words exist: says so, not "no words yet".

---

### Task 1: Theme, font, `lang="uk"`

**Files:** Modify `client/package.json`, `client/src/main.tsx`, `client/src/App.tsx`

**Produces:** `ff="heading"` renders Arsenal; `color="plum"` is the primary colour.

- [ ] `npm install @fontsource/arsenal` in `client`; import `@fontsource/arsenal/400.css` and `700.css` in `main.tsx` after the Mantine styles.
- [ ] In `main.tsx`, `createTheme` with `primaryColor: 'plum'`, `primaryShade: 8`, `black: '#16202E'`, `headings: { fontFamily: 'Arsenal, serif' }`, and `colors` for `plum`, `green`, `red`: ten shades each, light tints at 0–5 and the constraint value at 6–9, so every variant Mantine picks passes contrast.
- [ ] Muted text: pass `cssVariablesResolver` to `MantineProvider`, setting light `--mantine-color-dimmed` to `#4A5462` (`createTheme` cannot set it).
- [ ] In `App.tsx`, add `lang="uk"` to the Add form's Ukrainian input and the Ukrainian table cell.
- [ ] Verify: build and lint pass. In the browser, tabs and buttons are plum, "Pryvit" is Arsenal, and Delete, errors and "Muted" text are readable.
- [ ] Commit: `Add the Arsenal and plum theme`

### Task 2: Header, signed-out screen, Review first

**Files:** Modify `client/src/App.tsx`

**Produces:** `tab` state (`useState<string | null>('review')`) controlling `Tabs`; `words` becomes `useState<Word[]>()`, `undefined` until loaded.

- [ ] Share one popup: hold the pending `acquireTokenPopup` promise in a `useRef`, reuse it while pending, clear it in `finally`.
- [ ] Header in one row: `Title` "Pryvit" left; signed in, the name and a subtle "Sign out" right. The error `Alert` stays directly below.
- [ ] Signed out: "Привіт" (`lang="uk"`, `ff="heading"`, big-slot size `clamp(2.75rem, 12vw, 4.75rem)`), then "Learn Ukrainian words with audio and spaced repetition.", then "Sign in" at normal width.
- [ ] Tabs: controlled by `tab`, "Review" listed first. Table and `waitForProcessing` handle `words === undefined`.
- [ ] Verify: build and lint pass. Signed out and signed in look as above; reload lands on Review; Words still adds, edits and deletes.
- [ ] Commit: `Open on Review with a compact header`

### Task 3: Review screen and empty states

**Files:** Modify `client/src/Review.tsx`, `client/src/App.tsx`

**Consumes:** `tab`, `words` from Task 2.

**Produces:** new `Review` props `hasWords: boolean | undefined` (`words && words.length > 0`) and `onAddWords: () => void` (`setTab('words')`).

- [ ] Above the card: "{cards.length} left in this round". Drop the `Paper` border.
- [ ] Big slot: one `Text`, `ff="heading"`, `fz="clamp(2.75rem, 12vw, 4.75rem)"`, `lh={1.15}`, `overflowWrap: 'anywhere'`. It holds the Ukrainian (forward), or the English until "Check" and the Ukrainian after, with the English small above it. Set `lang` to match.
- [ ] "Show translation" gets `autoFocus` and `key={word.id}`.
- [ ] Example sentence in `ff="heading"`.
- [ ] Reverse grade buttons read "Next, counts as right" and "Next, counts as wrong"; "I was right" stays.
- [ ] No card: `hasWords === false` shows "No words yet." and an "Add words" button calling `onAddWords`; otherwise "Nothing to review right now. New and due words appear here."
- [ ] Verify: build and lint pass. Browser, both directions, with grades faked so local review state does not change: each Review Focus line.
- [ ] Commit: `Make the word the main element in review`
