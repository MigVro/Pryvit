# Word-first visual design

## Intent
Pryvit is a demo CV project and looks like stock Mantine. Make reviewing the first thing you see and the word the one large element. Everything else stays quiet.

## Goals
- Review is the first tab and the default.
- One large word slot, set in Arsenal.
- All text and button colours reach 4.5:1 on white.

## Not in scope
Phone layout for the word table, dark mode, API or database changes, new components or hooks, new features.

## Approaches
- **Keep the tabs, Review first (chosen):** client only, small diff.
- **Full-screen word, navigation as a small link:** more striking, more code, adding a word is further away.

## Theme (one `createTheme` call in `main.tsx`)
| Token | Value | Use |
|---|---|---|
| Plum (primary, shade 8) | `#5B2A86` | tabs, buttons, links |
| Ink | `#16202E` | text |
| Muted | `#4A5462` | secondary text |
| Green | `#1F7A3D` | "Correct", "Knew it" |
| Red | `#B3261E` | "Wrong", "Didn't", delete, errors |
| Display font | Arsenal 400 and 700 | logo, big slot, example sentence |
| Big slot size | `clamp(2.75rem, 12vw, 4.75rem)` | wraps long entries |

Body text keeps Mantine's default font. Arsenal is self-hosted through `@fontsource/arsenal` (OFL-1.1, new dependency).

## Screens
- **Header:** "Pryvit" left, name and "Sign out" right, one row.
- **Signed out:** large "Привіт", one line saying what the app does, "Sign in" button at normal width.
- **Review:** "N left in this round", big slot, Play, main button. The count is the current batch, not everything due.
  - Forward: the Ukrainian word is in the big slot; "Show translation" has focus.
  - Reverse: the English prompt is in the big slot. After "Check", the Ukrainian takes it and the English moves above it, small.
- **Grade buttons:** each says what it records, so colour is not the only cue ("Next, counts as wrong").
- **No words yet:** says so and offers a button to the Words tab.
- **Nothing due:** says so; new and due words will appear here.
- **Words:** same theme, Ukrainian cells and the Add input get `lang="uk"`.

## Pieces (one commit each)
1. Theme, font and `lang="uk"`.
2. Header, signed-out screen, Review as first tab. `/words` and `/words/due` then load together, so a popup token fallback must not open twice.
3. Review screen and empty states.

## Left to the builder
Spacing and the exact wording of the empty states.
