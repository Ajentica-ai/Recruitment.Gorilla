<!-- phase: DONE | branch: fix/RG-288/Query-keys | tasks: 3/3
     base: c5444f5 | updated: 2026-12-30
     next: PR review -->
# Plan: Mutations refresh the lists that really show the data
## Tasks
- [x] queryKeys.ts and every call site
- [x] Offers, draft approval, evaluations and rubrics refresh the right keys
- [x] A test per mutation on real cached queries; docs
## Tests (standard)
- Vitest: each mutation marks the expected cached queries out of date, and no others
