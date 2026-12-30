# A draft can be approved only once
- Source: issue #268 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/268 (also assigned to rayhan-ajentica)
- Type: bug (priority high)
## Request
- Approve, update and discard only while the draft is Pending; otherwise 409. Two approvals at once give one candidate.
- Approval is all or nothing. A CV already on a candidate cannot be approved again.
- The Approve button and Ctrl+Enter do nothing while an approval is running.
## Decisions
- Plan as written -> approved
## Assumptions
- Existing duplicates share one CV file: deleting one keeps the file while the other still uses it.
- A discarded draft stays discarded. Its CV can be uploaded again.
## Out of scope
- The other shortcut problems (#286), merging duplicates that already exist
