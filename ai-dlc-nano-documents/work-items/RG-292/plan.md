<!-- phase: DONE | branch: feature/RG-292/Unsaved-changes-guard | tasks: 4/4
     base: c5c3d19 | updated: 2026-12-30
     next: PR review -->
# Plan: Work in progress is saved or asked about, never dropped
## Tasks
- [x] UnsavedChangesGuard and useAskBeforeLeaving on the four screens, JSON import, upload tabs and sign-out
- [x] Evaluation autosave: one save at a time, retries, stops when refused, Saved just now
- [x] Data router in the app and the test helper
- [x] Reset the evaluation form per interview; end-to-end spec; docs and user guide
## Tests (standard, with care for saved evaluations)
- Vitest: link, back, tab close, session end, autosave timing, retry, refusal
- Playwright: autosave, reload, link, back, sign out, expired session; the app under /ats/
