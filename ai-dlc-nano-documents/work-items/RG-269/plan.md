<!-- phase: PLAN | branch: fix/RG-269/Validate-draft-approval | tasks: 0/4
     base: - | updated: 2026-12-30
     next: approved; starts when #268 is done -->
# Plan: Validate draft approval
## Tasks
- [ ] Failing tests first: each rule in the issue, nothing written
- [ ] Shared field-limit validator; approval runs the create checks and the duplicate check with allowDuplicate
- [ ] Bulk approve reports what it skipped and why
- [ ] Review screen: duplicate warning with "Approve anyway", length limits on the fields, bulk result; docs
## Tests (standard)
- every rule at its limit and one over, duplicate visible and hidden, bulk mix; Vitest for the warning and bulk result
## Files
- server: CandidateDraftService, new CandidateFieldLimits, DTOs, controller; client: DraftReviewWorkspace, api.ts, types
