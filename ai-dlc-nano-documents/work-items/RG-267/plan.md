<!-- phase: DONE | branch: fix/RG-267/Login-rate-limit | tasks: 5/5
     base: d73446a | updated: 2026-12-30
     next: PR review; #268 is stacked on this branch -->
# Plan: Sign-in rate limiting
## Tasks
- [x] Failing tests first: repeated failures are never refused; no hash is checked for an unknown email
- [x] Forwarded client address, per-address limits on login and refresh, per-email failure limit, 429 with Retry-After, audited
- [x] Verify against a dummy hash when the email is unknown
- [x] Sign-in page countdown; refresh keeps the session on a 429
- [x] auth.md and dev-setup.md; run in the app
## Tests (high blast radius: everyone signs in through this)
- limits, reset on success, separate people and addresses, spoofed header, office behind one address, timing, client messages
## Files
- server: Program, AuthController, AuthService, new LoginThrottle; client: LoginPage, api.ts, vite.config.ts
