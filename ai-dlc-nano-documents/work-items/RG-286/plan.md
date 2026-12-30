<!-- phase: DONE | branch: fix/RG-286/Draft-review-shortcuts | tasks: 3/3
     base: ddc7b61 | updated: 2026-12-30
     next: PR review -->
# Plan: Draft shortcuts leave typing alone and edits are never dropped silently
## Tasks
- [x] Pause the shortcuts while typing or with a dialog open
- [x] Track unsaved changes and ask before opening another draft
- [x] Shortcut list next to the search; docs and user guide
## Tests (standard)
- Vitest: typing, list click, shortcut, save, referral, filter, shortcut list
- Playwright: the existing draft review specs
