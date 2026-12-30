# Audit draft edits, discards, cancel moves and CV access
- Source: issue #279 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/279
- Type: feature (priority low)
## Request
- Audit rows for draft edits and discards, status changes caused by a cancel, and CV previews and downloads.
- The Audit page can filter by them.
## Decisions
- Field names only for a draft edit, never values
- One row per discarded draft, so its id finds it
- preview=true marks a preview; anything else is a download
## Out of scope
- Candidate.StatusChanged rows for offer actions, which have their own Offer rows
