<!-- phase: DONE | branch: fix/RG-269/Validate-draft-approval | tasks: 4/4
     base: 20c6250 | updated: 2026-12-30
     next: none -->
# Plan: Validate draft approval
## Tasks
- [x] Failing tests first: each rule in the issue, nothing written
- [x] Shared field-limit validator; approval runs the create checks and the duplicate check with allowDuplicate
- [x] Bulk approve reports what it skipped and why
- [x] Review screen: duplicate warning with "Approve anyway", length limits on the fields, bulk result; docs
## Tests (standard)
- every rule at its limit and one over, duplicate visible and hidden, bulk mix; Vitest for the warning and bulk result
## Files
- server: CandidateDraftService, new CandidateFieldLimits, DTOs, controller; client: DraftReviewWorkspace, api.ts, types
