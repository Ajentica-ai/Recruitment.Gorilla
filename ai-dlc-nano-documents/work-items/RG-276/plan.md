<!-- phase: DONE | branch: fix/RG-276/Concurrent-status-change | tasks: 4/4
     base: 9f5c230 | updated: 2026-12-30
     next: PR review -->
# Plan: Only one of several simultaneous status changes happens
## Tasks
- [x] Failing tests first: parallel bookings and cancels, a move checked against an old status
- [x] Claim the checked status in AddStatusAsync; 409 from the API
- [x] Cancel in one transaction under the interview lock
- [x] Client refresh on 409, dialog and board; docs
## Tests (high blast radius: concurrency)
- parallel requests over five rounds, a change between check and write; Vitest for the refresh
