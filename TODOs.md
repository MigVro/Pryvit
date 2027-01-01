# TODOs

Ideas to make Pryvit more effective. Suggested order: 1, 3, 2.

## Fix first (small)

1. **Edit and delete words** (2026-12-20). Done and verified live 2026-12-20.
2. **Reverse review with typing** (2026-12-20). Show English, type the Ukrainian. Needs a Ukrainian keyboard. Done 2026-12-20. Verified live 2026-12-22.

## More effective (medium)

3. **Example sentence per word, with audio** (2026-12-20). The Worker asks an LLM for a short sentence while processing the word. Needs cost limits and handling of bad output. Adds a paid service (cost not checked). Done and verified live 2026-12-20.
4. **Paste a text, pick the words** (2026-12-20). Add the unknown words from a pasted text and keep the source sentence. Could replace the CSV CLI. Built and deployed 2026-12-28.

## Smaller

5. **Word stress marks** (2026-12-20). From Wiktionary; ambiguous and unknown words stay unmarked. Done, deployed and verified live 2026-12-30.
6. **Remove the "Who am I?" debug button** (2026-12-20). Do this before any demo. Done 2026-12-21.

## Earlier after-new-year list

7. **Track online resources** (2026-12-20).
8. **Other users** (2026-12-20). Needs open sign-up, quota protection and a check of the Speech terms for public use.

## Fixes

10. **Stop polling when the Worker is done** (2026-12-22). A skipped sentence made the client poll its full 20 s. `ProcessedAt` column added. Done and deployed 2026-12-22. Verified live 2026-12-23.
11. **Missing audio blob gives 404, not 500** (2026-12-22). `IAudioStore.OpenAsync` returns null for a missing blob. Done 2026-12-22. Deployed and verified live 2026-12-23.
12. **Run a PR through CI** (2026-12-23). Check that the `pull_request` trigger builds and tests, and skips the Azure login and deploy steps. Done and verified 2026-12-23 (PR #1: build and tests passed, deploy steps skipped).

## Later

14. **Check quick taps on the Read tab** (2026-12-29). Done 2026-12-29: 16 words added in 23 s were all processed, with no warnings or failures in the Worker logs (`words-poison` not read directly). All HTTP calls returned 200, so recovery from Speech F0 throttling is still untested.
15. **Make the GitHub repo public** (2026-12-30). Done 2027-01-01.

## Nice to have

16. **English word to Ukrainian** (2026-12-31). Enter an English word and get the Ukrainian one. Recommended: a Translate button that fills the add form, so it can be corrected before saving (a lone English word is ambiguous).

19. **Pronunciation practice with the microphone** (2027-01-01). Azure pronunciation assessment has no `uk-UA`, so no scores. Options:
    - Record and compare (first): play the app's audio, then your recording. Client only.
    - "Did it understand me?": Azure speech-to-text compared with the expected text. Yes or no; may accept sloppy speech, doesn't check stress. Needs an API endpoint and audio conversion.
    - The browser's speech recognition: no backend, support varies, audio goes to the browser vendor. Ukrainian quality not checked.

## Grammar

17. **Plural drills** (2026-12-31). The cases in the plural, nominative included (стіл → столи). Done and deployed 2027-01-01.
18. **Verb tenses** (2026-12-31). Conjugation by tense, and aspect. Done 2027-01-01: present, past, future and typing the aspect partner, live.
