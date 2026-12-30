<!-- phase: DONE | branch: fix/RG-284/Cross-tab-session | tasks: 4/4
     base: 7375053 | updated: 2026-12-30
     next: PR review -->
# Plan: Tabs share one session without signing each other out
## Tasks
- [x] Failing tests first: parallel refreshes, sign-out during a refresh
- [x] Atomic rotation, grace period, sign-out follows the replacement
- [x] One renewal per tab, a lock across tabs, BroadcastChannel news
- [x] End-to-end spec with several tabs; docs and user guide
## Tests (high blast radius: auth and concurrency)
- Five rounds of six parallel refreshes, and of sign-out against refresh, over HTTP
- Grace expiry, sign-out, password change and deactivation
- Playwright: two tabs, then five opening together with and without locks
