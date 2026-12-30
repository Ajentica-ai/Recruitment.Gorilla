# Only one of several simultaneous status changes happens
- Source: issue #276 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/276
- Type: bug (priority medium)
## Request
- Two parallel moves: one succeeds, one is a 409, with one interview and one set of notifications.
- The client shows the reason and refreshes.
## Decisions
- Conditional update like #268, not a concurrency token: a token would fail unrelated profile edits
