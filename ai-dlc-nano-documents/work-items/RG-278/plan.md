<!-- phase: DONE | branch: fix/RG-278/Assignable-users-access | tasks: 2/2
     base: d01ad66 | updated: 2026-12-30
     next: PR review -->
# Plan: Interviewers cannot list every user
## Tasks
- [x] Role gate on the endpoint, one test per role
- [x] Check that no Interviewer page calls it; docs
## Tests (high blast radius: permissions)
- 200 for Super Admin, Admin and Recruiter, 403 for Interviewer
