# A failed load looks like a failure
- Source: issue #287 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/287
- Type: bug (priority medium)
## Request
- Users, job openings, option chips and notifications show a failed load as an empty list.
- CV preview errors are swallowed; a duplicate email should show on the Email field.
## Decisions
- Show the error only when there is nothing to show: after a failed refresh the earlier list stays
- Same fix for the draft queue, which said everything was reviewed when it failed to load
- The save message already shows the server's reason on develop; only the inline email part was missing
