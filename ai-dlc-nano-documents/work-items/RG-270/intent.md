# Candidate fields that are too long are refused, not a 500
- Source: issue #270 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/270
- Type: bug (priority medium)
## Request
- Create, update and status change return 400 naming the field when a value is longer than its column.
- The forms stop at the same limits.
## Decisions
- One shared validator with draft save and approval (#269)
- Limits count the trimmed value, so the trimmed value is stored
