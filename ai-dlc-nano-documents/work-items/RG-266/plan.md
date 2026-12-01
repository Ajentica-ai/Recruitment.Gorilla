<!-- phase: WRAP-UP | branch: fix/RG-266/Password-change-revokes-sessions | tasks: 10/10
     base: b9eceb7 | updated: 2026-12-01
     next: commit, push, open PR (Closes #266) -->
# Plan: password change revokes sessions
## Tasks
- [x] Add `PasswordChangedAt` (DateTime?) column to `Users` + migration
- [x] `AuthService.ChangePasswordAsync`: revoke all tokens, re-issue a fresh pair for the caller, return it
- [x] `UserService.ResetPasswordAsync`: revoke all tokens (no survivor)
- [x] `OnTokenValidated` (Program.cs): reject access tokens issued before `PasswordChangedAt`
- [x] `AuthController.ChangePassword`: return `Ok(ToResult(pair))` + set refresh cookie (not NoContent)
- [x] `UsersController.ResetPassword`: no response-body change, tokens just die server-side
- [x] Frontend `api.ts` + types: `changePassword` returns `AuthResult` (not void)
- [x] Frontend `ChangePasswordPage`: comment updated; still calls refresh() after to re-sync
- [x] Tests: `AuthServiceTests` — two sessions, change password, assert other session's refresh returns 401
- [x] Tests: `AuthServiceTests` — admin reset, assert both sessions die
## Tests
- High blast radius tier. 1047 backend passed, 468 frontend passed. TypeScript and lint clean.
## Files
- Models/User.cs, Migrations/20261201140816_AddPasswordChangedAt*
- Services/AuthService.cs, Services/UserService.cs
- Program.cs (OnTokenValidated)
- Controllers/AuthController.cs
- client/src/services/api.ts
- client/src/pages/ChangePasswordPage.tsx
- Tests: AuthServiceTests.cs (4 updated/new cases)
