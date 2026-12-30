<!-- phase: DONE | branch: fix/RG-274/Upload-progress-leak | tasks: 3/3
     base: 53a50e6 | updated: 2026-12-30
     next: PR review -->
# Plan: Upload progress reaches only the uploader
## Tasks
- [x] Failing test first: two real hub connections
- [x] User id from the sub claim, Clients.User only, no hub methods, no broadcast
- [x] Client: no join, stop listening on close; docs
## Tests (high blast radius: personal data)
- an Interviewer asking for an Admin's batch over a real web socket; Vitest for the listener
