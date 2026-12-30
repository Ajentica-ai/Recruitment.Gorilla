<!-- phase: DONE | branch: feature/RG-277/Token-purge-and-indexes | tasks: 3/3
     base: 4fb86b4 | updated: 2026-12-30
     next: PR review -->
# Plan: Purge old refresh tokens and index hot columns
## Tasks
- [x] RefreshTokenPurge in batches, run by HousekeepingWorker
- [x] Migration AddHotColumnIndexes
- [x] Time the migration on a large scratch database; docs
## Tests (high blast radius: deletion and migration)
- active, lately and long expired or revoked tokens, a zero and a negative setting; migration up and down on 200,000 rows
