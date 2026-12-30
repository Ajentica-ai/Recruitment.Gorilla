# Purge old refresh tokens and index hot columns
- Source: issue #277 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/277
- Type: improvement (priority low)
## Request
- Delete refresh tokens that expired or were revoked long ago.
- One migration with the six missing indexes.
## Decisions
- Keep them 30 days, configurable, never less than one
- A new daily HousekeepingWorker, which #280 also uses for log files
