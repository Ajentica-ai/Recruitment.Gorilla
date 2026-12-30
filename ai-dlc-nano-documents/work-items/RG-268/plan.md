<!-- phase: DONE | branch: fix/RG-268/Approve-draft-once | tasks: 4/4
     base: ce2ebe0 | updated: 2026-12-30
     next: PR review; #269 is stacked on this branch -->
# Plan: A draft can be approved only once
## Tasks
- [x] Failing tests first: approve twice, after discard, in parallel; update and discard an approved draft
- [x] Claim the draft with one conditional update, in one transaction with the insert; 409 for the rest
- [x] Delete a CV file only when no other candidate uses it
- [x] Review screen: actions only on pending drafts, no double approve, refresh on 409; docs
## Tests (high blast radius: creates candidates, deletes files)
- the above through the API, rollback on failure, shared file on delete; Vitest for the double click and Ctrl+Enter
## Files
- server: CandidateDraftService, CandidateDraftsController, CandidateService; client: DraftReviewWorkspace
