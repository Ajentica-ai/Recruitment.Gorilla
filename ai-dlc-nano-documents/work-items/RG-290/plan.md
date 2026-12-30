<!-- phase: DONE | branch: fix/RG-290/Kanban-touch-advance | tasks: 2/2
     base: 5b11212 | updated: 2026-12-30
     next: PR review -->
# Plan: Move a candidate on the board from a phone
## Tasks
- [x] Advance visible and finger-sized without hover, named after the candidate
- [x] Phone spec; the old board spec looked for a class that no longer exists; user guide
## Tests (standard)
- Playwright at 375 px with touch: tap Advance, the candidate moves; fails without the fix
