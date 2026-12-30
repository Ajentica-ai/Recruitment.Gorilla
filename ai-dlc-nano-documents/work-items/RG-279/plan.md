<!-- phase: DONE | branch: feature/RG-279/Audit-trail-gaps | tasks: 3/3
     base: 4dd0ccb | updated: 2026-12-30
     next: PR review -->
# Plan: Audit draft edits, discards, cancel moves and CV access
## Tasks
- [x] Draft service, cancel path and both CV endpoints write rows
- [x] Client marks previews; Audit page filter
- [x] Tests per action; docs and user guide
## Tests (standard)
- action, record type, id and person for each, and three cases that must not write a row; Vitest for the filter
