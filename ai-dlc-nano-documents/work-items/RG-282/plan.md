<!-- phase: DONE | branch: fix/RG-282/Settings-load-failure | tasks: 3/3
     base: 66ee6e5 | updated: 2026-12-30
     next: PR review -->
# Plan: A settings form never saves over settings it could not load
## Tasks
- [x] Failing tests first: failed load on both tabs, Slack reason
- [x] Render the form only with data; keep it when a later refresh fails
- [x] Server reason for Slack save and test; docs
## Tests (standard)
- failed load, retry, failed refresh while editing, refused save
