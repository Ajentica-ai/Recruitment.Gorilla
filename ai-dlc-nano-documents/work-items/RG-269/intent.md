# Draft approval checks what creating a candidate checks
- Source: issue #269 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/269 (also assigned to rayhan-ajentica)
- Type: bug (priority medium)
## Request
- Approval validates email format, referral details, an active source, field lengths and a duplicate email.
- 400 or 409 with nothing written. The review screen warns about a duplicate like the create form does.
## Decisions
- Bulk approve and duplicates? -> skip them and list every skipped draft with the reason
## Assumptions
- One shared length validator, used for draft approve and draft save. Candidate create, update and status change stay with #270.
- A duplicate's name and link are shown only to someone who may open that candidate.
## Out of scope
- #270 for the other endpoints
