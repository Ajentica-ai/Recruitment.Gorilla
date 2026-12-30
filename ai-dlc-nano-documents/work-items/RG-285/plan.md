<!-- phase: DONE | branch: fix/RG-285/Upload-listener-test | tasks: 2/2
     base: dfa5993 | updated: 2026-12-30
     next: PR review -->
# Plan: The upload page leaves no progress listener behind
## Tasks
- [x] Three visits under StrictMode leave one listener; a late connection adds none
- [x] Break the fix in both ways to see each test fail
## Tests (standard, tests only)
- Vitest with a hub that counts its handlers
