<!-- phase: DONE | branch: fix/RG-283/Offer-date-timezone | tasks: 3/3
     base: cc698d0 | updated: 2026-12-30
     next: PR review -->
# Plan: Offer dates are the picked day everywhere
## Tasks
- [x] Failing tests first: the card in three timezones, the form's payload
- [x] DateOnly in the entity, DTOs and validator; migration OfferDatesAsCalendarDays
- [x] Form sends and card shows plain days; docs
## Tests (high blast radius: migration)
- Vitest under Asia/Dhaka, America/New_York and UTC; an API round trip
- Migration up and down on a scratch database, with 23:59:59.999999 and null
