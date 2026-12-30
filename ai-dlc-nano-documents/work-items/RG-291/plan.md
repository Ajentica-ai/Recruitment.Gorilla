<!-- phase: DONE | branch: fix/RG-291/Session-expiry-return | tasks: 3/3
     base: 67045fa | updated: 2026-12-30
     next: PR review -->
# Plan: An expired session brings you back to the same page
## Tasks
- [x] Failing tests first: the event, the return address, the message
- [x] Event, AuthProvider, ProtectedLayout and login message
- [x] Storage access on the Candidates page; end-to-end spec; docs
## Tests (high blast radius: auth)
- Vitest for the interceptor, the guard, the login page and blocked storage
- Playwright: expire, sign in, same page, no page load
