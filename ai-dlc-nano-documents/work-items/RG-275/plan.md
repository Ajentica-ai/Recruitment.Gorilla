<!-- phase: DONE | branch: fix/RG-275/Delete-candidate-files | tasks: 3/3
     base: db4e3f3 | updated: 2026-12-30
     next: PR review -->
# Plan: Deleting a candidate removes only what is theirs
## Tasks
- [x] Failing tests first: approved, pending, discarded and shared drafts, failed delete
- [x] Delete the approved draft in the same save, check drafts before removing a file
- [x] Log a file that cannot be removed; docs
## Tests (high blast radius: deletion)
- each draft status, two candidates sharing one CV, a delete that fails
