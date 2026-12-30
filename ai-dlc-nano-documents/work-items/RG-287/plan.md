<!-- phase: DONE | branch: fix/RG-287/Failed-loads-visible | tasks: 3/3
     base: a7086ed | updated: 2026-12-30
     next: PR review -->
# Plan: A failed load looks like a failure
## Tasks
- [x] LoadError with a retry on the five lists
- [x] Message when a CV cannot be opened, on the candidate page and in the profile
- [x] 409 on save goes to the Email field with focus; docs
## Tests (standard)
- Vitest: a rejected query and a retry per list, a failed refresh, 409 and 400 on save, a failed CV preview
