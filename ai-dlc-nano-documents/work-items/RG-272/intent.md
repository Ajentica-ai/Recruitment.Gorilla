# One bad audit entry cannot drop the others
- Source: issue #272 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/272
- Type: bug (priority medium)
## Request
- Audit text that is too long is shortened.
- When a batch fails, the other entries are still saved.
## Decisions
- Plan as written -> approved
## Out of scope
- Entries lost while the database is unreachable
