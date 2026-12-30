<!-- phase: DONE | branch: fix/RG-281/Clear-cache-on-logout | tasks: 3/3
     base: 5488e81 | updated: 2026-12-30
     next: PR review -->
# Plan: Signing out forgets everything the user loaded
## Tasks
- [x] Failing tests first: sign-out, sign-in over a session, failed and changed refresh
- [x] session.ts, queryClient.ts, hub stop, calls from AuthContext and the refresh interceptor
- [x] End-to-end spec with two users on one tab; docs
## Tests (high blast radius: personal data)
- Vitest for each way a session ends; end to end with and without the fix
