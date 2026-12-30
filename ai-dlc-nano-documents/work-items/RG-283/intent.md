# Offer dates are the picked day everywhere
- Source: issue #283 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/283
- Type: bug (priority medium)
## Request
- An offer's start and expiry must show the picked day in every timezone, on the card and in the PDF.
- Decide in which zone the expiry day ends.
## Decisions
- Storage? -> date-only columns with a migration (user confirmed)
- The expiry day is judged in UTC, as before, so it is never cut short for the team in UTC+6
- The migration cuts the time off before converting, because MySQL rounds half a second up
