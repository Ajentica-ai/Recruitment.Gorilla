# Employee lookup for the referrer fields (GorillaHR directory)
- Source: issue #157 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/157 (also assigned to tahmidsparrow)
- Type: feature
## Request
- Replace the three free-text referrer inputs with a lookup in the GorillaHR employee directory, at all four places.
- Part 1 of the issue is the API contract for GorillaHR; part 2 is our consumer, built before their API exists.
- When the directory is off or down, the fields work exactly as today and no save ever fails because of it.
## Decisions
- Include ReferenceSource? -> yes, stamped by the server
- Plain http for a mock? -> only localhost, only in Development; https everywhere else
## Assumptions
- The issue's design is followed as written: never-throw transport, `{ available, reason, items, truncated }` with 200, caches of
  60 s / 15 min / 30 s after a failure, off until a Super Admin turns it on.
## Out of scope
- Endpoint 3 (full roster), backfill of old referrals, referral analytics (phase d in the issue)
