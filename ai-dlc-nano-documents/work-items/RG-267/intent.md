# Rate-limit sign-in and stop it revealing which emails have accounts
- Source: issue #267 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/267 (also assigned to rayhan-ajentica)
- Type: bug (security, priority medium)
## Request
- Limit sign-in attempts per client address and per email, and refresh more loosely: 429 with Retry-After.
- Same response time for an unknown email as for a known one.
- The sign-in page says how long to wait.
## Decisions
- Account lockout too? -> no, limits only: 5 failures per email then a 5-minute wait, 30 attempts a minute per address, 300 refreshes
## Assumptions
- The address is the first one in X-Forwarded-For, from the right, that is not a private proxy: API <- web nginx <- host nginx.
- The per-email limit counts failures only and treats unknown emails the same, so it reveals nothing either.
- Limits live in memory: they reset on a restart and are per API instance. There is one instance today.
- A 429 on refresh must not sign the user out.
## Out of scope
- CAPTCHA, multi-factor sign-in, limits on other endpoints
