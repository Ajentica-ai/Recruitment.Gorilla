# Deleting a candidate removes only what is theirs
- Source: issue #275 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/275
- Type: bug (priority low)
## Request
- Rows first, then files, and only files nothing references.
- Decide what happens to the source draft.
## Decisions
- Source draft? -> delete the approved draft with the candidate (user confirmed)
## Out of scope
- Drafts left behind by candidates deleted earlier
