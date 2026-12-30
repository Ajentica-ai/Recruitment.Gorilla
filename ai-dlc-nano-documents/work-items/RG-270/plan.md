<!-- phase: DONE | branch: fix/RG-270/Candidate-field-limits | tasks: 3/3
     base: bed8594 | updated: 2026-12-30
     next: PR review -->
# Plan: Candidate fields that are too long are refused, not a 500
## Tasks
- [x] Failing tests first: every field at its limit and one over
- [x] CandidateFieldLimits covers create, update, drafts and status changes
- [x] maxLength in the forms, server reason shown on refusal; docs
## Tests (standard)
- every field on create and update, rows, status text, reason for a past interview; Vitest for the server reason
