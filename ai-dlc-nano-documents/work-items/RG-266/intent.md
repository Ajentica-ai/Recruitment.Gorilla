# Changing or resetting a password leaves existing sessions valid
- Source: issue #266 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/266
- Type: bug
## Request
- `ChangePasswordAsync` and `ResetPasswordAsync` save the new hash but do not revoke refresh tokens.
- `RefreshAsync` only checks the token is active, so a stolen cookie keeps rotating for the full 7-day window.
- After password change: revoke all refresh tokens for the user, re-issue only the caller's own session.
- After admin reset: revoke all sessions (no survivor).
- Optional: store `PasswordChangedAt` and reject access tokens issued before it in `OnTokenValidated`.
## Decisions
## Out of scope
## Follow-ups
