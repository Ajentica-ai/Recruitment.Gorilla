# The upload page leaves no progress listener behind
- Source: issue #285 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/285
- Type: bug (priority medium), already fixed
## Request
- One progress handler per visit to Upload was never removed.
## Decisions
- Already fixed: #274 moved the clean-up into the effect, #281 stops the connection on sign-out. Add the missing tests only (user confirmed)
