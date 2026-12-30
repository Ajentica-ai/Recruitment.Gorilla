# An expired session brings you back to the same page
- Source: issue #291 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/291
- Type: bug (priority low)
## Request
- A failed renewal reloads the app at the login page and forgets the page.
- The Candidates page crashes when the browser blocks storage.
## Decisions
- A session-expired event through services/session.ts, so the route guard redirects as it does for a visitor
- The return address keeps the filters
- Signing out on purpose still forgets the page, also when a late request finds the session gone
