# Signing out forgets everything the user loaded
- Source: issue #281 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/281
- Type: bug, security (priority high)
## Request
- Clear the query cache on sign-out, forced sign-out and a change of user.
- Stop the SignalR connection on sign-out.
## Decisions
- A small registry in services/session.ts, so the cache and the hub each clean up after themselves
