# Saving an evaluation never ends in a 500
- Source: issue #271 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/271
- Type: bug (priority medium)
## Request
- 400 for text over its limit and for a repeated criterion.
- Parallel first saves leave one row; a double submit notifies once.
## Decisions
- Lock the interview row instead of catching the index error; the offer actions already lock this way
