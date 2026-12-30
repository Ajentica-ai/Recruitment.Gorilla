# A settings form never saves over settings it could not load
- Source: issue #282 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/282
- Type: bug (priority high)
## Request
- An error with a retry instead of a blank form when the settings cannot be loaded.
- The server's reason for Slack errors.
## Decisions
- The form needs loaded settings to render at all, so Save cannot exist without them
