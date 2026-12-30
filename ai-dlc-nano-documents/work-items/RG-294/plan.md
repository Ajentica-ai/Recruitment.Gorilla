<!-- phase: DONE | branch: feature/RG-294/Confirm-high-impact-actions | tasks: 3/3
     base: 80ccc7e | updated: 2026-12-30
     next: PR review -->
# Plan: High-impact actions ask first
## Tasks
- [x] Dialogs for Approve Selected, Discard Selected and Discard Draft, with a note about unsaved changes
- [x] Dialog for Deactivate, with a refusal shown inside it
- [x] ConfirmModal keeps its text while closing; specs, docs and user guide
## Tests (standard)
- Vitest: each action opens its dialog and calls the API only after a yes
- Playwright: the whole suite
