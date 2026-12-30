<!-- phase: DONE | branch: fix/RG-272/Audit-batch-loss | tasks: 3/3
     base: 13bb41e | updated: 2026-12-30
     next: PR review -->
# Plan: One bad audit entry cannot drop the others
## Tasks
- [x] Failing tests first: oversized entry in a batch, refused row, long cancel reason
- [x] Shorten to the column lengths in AuditService
- [x] Save one by one after a refused batch, log the lost entry; docs
## Tests (standard)
- the real worker over a real queue, plus a cancel through the API
