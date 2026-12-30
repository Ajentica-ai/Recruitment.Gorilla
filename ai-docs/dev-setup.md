# Dev Setup & Run

## Prerequisites
- .NET 10 SDK
- Node.js 20+
- MySQL 8+ (running on `localhost:3306`)
- `dotnet-ef` CLI **9.0.0**: `dotnet tool install --global dotnet-ef --version 9.0.0`

## 1. Secrets (per machine, not committed)
All three live in **.NET user secrets** for the API project.
```bash
cd server/Recruitment.Gorilla.API

# DB connection
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost;Port=3306;Database=RecruitmentGorilla;User=root;Password=<yours>;"

# JWT signing key (must be >= 32 bytes)
dotnet user-secrets set "Jwt:Key" "<random base64 key>"

# Admin password hash (default login admin/admin)
dotnet user-secrets set "Auth:PasswordHash" "<pbkdf2 hash>"

# Encryption root key — REQUIRED (app fails to start without it). Encrypts secrets stored at
# rest (the in-app SMTP password). Must be STABLE across restarts/containers, else stored
# ciphertext becomes undecryptable. 32+ random chars.
dotnet user-secrets set "Encryption:Key" "<random base64 key>"

# Outbound email — OPTIONAL fallback. Email is normally configured in-app (Configuration →
# Email, SuperAdmin) and stored encrypted in the DB. These user-secrets/config values are only
# used as a fallback when no DB row exists (or it's disabled). If neither is set, the queued
# email is marked Failed by the outbox worker; EmailService.SendAsync itself never throws, so
# the operation that triggered the email (creating a user, scheduling an interview, ...) is
# never broken by it.
dotnet user-secrets set "Smtp:User" "notifications@yourdomain.com"
dotnet user-secrets set "Smtp:Password" "<16-char app password>"
dotnet user-secrets set "Smtp:FromAddress" "notifications@yourdomain.com"

# Outbound email via the HTTP notification API — OPTIONAL fallback, used only when there's no
# EmailSetting row at all, or it's disabled, and Email:Provider resolves to HttpApi. An enabled
# in-app row with the Notification API selected always uses its own key (or none); it never falls
# back to this value, so a blank key on an enabled row is never silently filled in from config.
# This value itself is a plain user-secret/env var, not encrypted at rest the way the DB row's key is.
dotnet user-secrets set "EmailApi:ApiKey" "<notification API key>"

# Outbound Slack — OPTIONAL fallback, same pattern as Smtp above. Slack is normally configured
# in-app (Configuration → Slack, SuperAdmin) and stored encrypted in the DB. This is only used
# when no DB row exists (or it's disabled). If neither is set, SlackService skips sending.
dotnet user-secrets set "Slack:BotToken" "<xoxb-... bot token>"
```
**Email is configured in-app** by a SuperAdmin at **Configuration → Email**: a provider choice
(SMTP, or the HTTP notification API), each with its own fields (SMTP: host, port, username,
password, from-address, STARTTLS; Notification API: base URL, API key, allowed recipient domains)
plus a shared sender display name, an Enabled toggle and a **Send test email** button. Every secret
(the SMTP password, the API key) is encrypted at rest (`SecretProtector`, AES-GCM keyed by
`Encryption:Key`) and never returned to the client. The `Smtp:*`/`EmailApi:*` config/`appsettings`
values are a **fallback** only, picked between by `Email:Provider` (default `Smtp`). Gmail/Workspace
app passwords require 2-Step Verification. Absolute links in emails and Slack come from
`PublicLinks.BaseUrl` (#327): a real `App:ClientBaseUrl` wins; a localhost value (the
`appsettings.json` default `http://localhost:5173`, the compose default `http://localhost:8090`)
counts as unset, and the browser's `Origin` header on the request that triggers the message is
used instead, then the last `Origin` seen on a signed-in request (for background work such as
reminders), else the link is left out. So no deployment needs it set, but setting it pins the
address. In
Docker, provide `Encryption__Key` (and any fallback `Smtp__*`/`EmailApi__ApiKey`/`Slack__BotToken`)
as environment variables. See [specs/email-outbox-and-notification-api.md](specs/email-outbox-and-notification-api.md).

**Slack is configured in-app** the same way, at **Configuration → Slack** (SuperAdmin): a bot
token, an Enabled toggle, and a per-category checklist of which notifications also go to Slack
(the rest stay in-app/email only) — plus a **Send test message** button. Create the bot at
api.slack.com/apps with the scopes `chat:write`, `users:read`, `users:read.email`, install it to
your workspace, and paste the Bot User OAuth Token (`xoxb-...`). Recipients are matched by their
Recruitment Gorilla **email address** via Slack's `users.lookupByEmail`, so a user only gets a DM
if that same email exists in the Slack workspace — there is no separate Slack user mapping to
maintain. See [specs/slack-notifications.md](specs/slack-notifications.md).

### Generate a JWT key + password hash (PowerShell)
```powershell
# Random signing key
$k = New-Object byte[] 64; [Security.Cryptography.RandomNumberGenerator]::Fill($k)
[Convert]::ToBase64String($k)

# PBKDF2-HMAC-SHA256 hash, format "iterations.saltB64.hashB64"
$pass = "admin"
$salt = New-Object byte[] 16; [Security.Cryptography.RandomNumberGenerator]::Fill($salt)
$iter = 100000
$pb = New-Object Security.Cryptography.Rfc2898DeriveBytes($pass,$salt,$iter,[Security.Cryptography.HashAlgorithmName]::SHA256)
"$iter.$([Convert]::ToBase64String($salt)).$([Convert]::ToBase64String($pb.GetBytes(32)))"
```
The hash format and algorithm must match `AuthService.VerifyPassword` (PBKDF2-SHA256, 32-byte key). The secret only seeds the **first** Super Admin (when no such user exists yet). Changing it later does nothing on its own: a restart never overwrites a password the admin has set (#265).

**Break-glass reset of the Super Admin password.** If the admin is locked out or the password may have leaked, regenerate a hash with a new `$pass`, update the `Auth:PasswordHash` secret, and start the API once with `Auth:ResetSeedAdminPassword=true` (for example `$env:Auth__ResetSeedAdminPassword="true"; dotnet run ...`). If the stored hash differs, the API replaces it, sets `MustChangePassword`, revokes that admin's refresh tokens, and logs a warning. The setting stays in effect until you remove it, so **remove it after that one start**; left on, every restart resets the password to the configured hash again.

## 2. Database
```bash
cd server/Recruitment.Gorilla.API
dotnet ef database update     # creates the DB + tables if needed
```

## 3. Run (two terminals)
```bash
# Backend — localhost only (do NOT bind 0.0.0.0)
cd server/Recruitment.Gorilla.API
$env:ASPNETCORE_ENVIRONMENT="Development"      # loads user secrets, enables Swagger
dotnet run --urls http://localhost:5134

# Frontend
cd client
npm install
npm run dev                                    # http://localhost:5173
```
Login: **admin / admin**. Swagger: `http://localhost:5134/swagger`.

## 4. Verify a change
```bash
# Backend (stop the running API first — it locks the exe)
cd server/Recruitment.Gorilla.API && dotnet build

# Frontend typecheck
cd client && npx tsc -b
```
Smoke-test through the proxy: `http://localhost:5173/api/...` should behave like the API (401 without a token, 200 after login).

## 4a. Try the employee directory lookup locally
Run any small HTTP server that answers `GET /v1/employees/search?q=` and `GET /v1/employees/{id}` as described in
[hr-employee-directory-referrer-lookup.md](specs/hr-employee-directory-referrer-lookup.md), then set it at Configuration >
Employee directory. `http://localhost:<port>` is accepted only while the API runs in Development.

## 4b. Run the tests
```bash
# Backend (service-layer, real MySQL)
cd server && dotnet test          # runs Recruitment.Gorilla.Tests

# Frontend (Vitest: pure utils + auth derivation)
cd client && npm test             # vitest run  (npm run test:watch to watch)
```
**Frontend tests** (Vitest + Testing Library, jsdom) cover pure logic (`utils/*`), `AuthContext`
role-derivation flags, and logic-heavy components (`StatusTimeline`, `EvaluationForm` submit gate,
`CandidateForm` validation/auto-select) — no network (the API module is mocked via `vi.mock`). Fast,
no MySQL needed. **Backend tests** = service-layer unit tests + **`WebApplicationFactory` integration
tests** (real HTTP pipeline + JWT auth, asserting the `[Authorize]` attributes per role) + `AuthService`
/ `PasswordHasher`:
- **Require the local MySQL server running** (the tests use real MySQL/Pomelo, not an in-memory fake).
- Each run creates **throwaway databases** (`RG_Test_{guid}` for unit, `RG_ITest_{guid}` for the booted
  API), migrates them (schema + seed), runs, then **drops** them — the real `RecruitmentGorilla`
  database is never touched.
- The connection comes from the env var **`RG_TEST_MYSQL`** if set, otherwise the API's **user-secrets**
  `ConnectionStrings:DefaultConnection` (the test project shares the API's `UserSecretsId`); only the
  database name is swapped. No credential is committed.
- Isolation/pattern: one migrated DB per run (xUnit collection fixture, classes run sequentially) +
  a **transaction rolled back per test** (unit) or committed-then-dropped (integration). Data builders
  live in `Recruitment.Gorilla.Tests/Infrastructure/` (`TestData.cs`, `ApiFixture.cs`).
- A service test that depends on who is calling builds that caller with `DbTestBase.SignedIn(userId,
  roles)`. Don't build a `CurrentUser` over the framework's `HttpContextAccessor`: it keeps the context
  in shared ambient state, so every `CurrentUser` in the test becomes whoever signed in last.

### E2E suite (Playwright)
```bash
# 1. Start the dev stack (API :5134 + client :5173) as in §3.
# 2. One-time browser download:
cd client && npx playwright install chromium
# 3. Fill in credentials: copy e2e/.env.e2e.example to e2e/.env.e2e.
# 4. Run everything:
npm run e2e
```
Runs against the **live dev stack**. Credentials come from `e2e/.env.e2e`, which is gitignored:
real environment variables still win, so CI can inject them. Specs live in `client/e2e/`; Vitest
ignores them (it only scans `src/`).

**The suite cleans up the data it creates** (#179). The CV upload, JSON import and education/experience specs drive the UI and
create drafts and candidates; `e2e/cleanup.ts` (`cleanUpCreatedData()`, called inside each `describe`) records the ids each test
creates from its own page's network responses and deletes exactly those afterwards: candidates first, then the drafts (discarded,
then bulk-deleted). It is per test, not a snapshot diff, because Playwright runs spec files in parallel. Seeds made with
`seedCandidate`/`uploadDraft` remove their draft too. Cleanup needs an Admin login (`E2E_ADMIN_EMAIL`/`E2E_ADMIN_PASSWORD`),
never fails a test, and warns when it cannot run. A new spec that uploads, imports or approves should call `cleanUpCreatedData()`.

`interview-reschedule.spec.ts` checks the live form and required cancellation reason without writing.
Its upload, book, move, cancel, and rebook test runs only when `E2E_ISOLATED=1` and the Playwright
base URL uses a loopback port other than 5173. Run that test against a dedicated throwaway MySQL
database, a locally bound API, and a Vite proxy pointed at that API; disable outbound email and Slack
providers in that stack. The test intentionally leaves its fixture in the throwaway database so the
timeline and notification history remain available for assertions until the database is removed.
Set `VITE_API_PROXY_TARGET=http://localhost:<isolated-api-port>` when starting Vite for this test;
its default remains `http://localhost:5134`.

**A spec either passes or skips with a reason** (issue #83). Skips are expected and say what is
missing, which is why a red run means something real:

| Spec | Skips when |
|---|---|
| `smoke`, `dialog-footer-visible`, `drawer-*`, `rubric-editor-layout` | credentials are unset |
| `recruiter-scope` | either the Recruiter (`E2E_EMAIL`) or the Admin (`E2E_ADMIN_EMAIL`) credentials are unset |
| `analytics-and-upload`, `offer-management` | the signed-in user can see no candidates |
| `responsive-card-header` | the dashboard has no cards; its interview leg also needs an interview the account is **assigned to** (not merely able to view), which it checks via `canEvaluate` |
| `screenshot-interview` | `E2E_INTERVIEW_ID` is unset |
| `compose` | nothing answers on `COMPOSE_BASE_URL` (it tests the Docker stack, not Vite) |

Credentials worth knowing: `E2E_EMAIL` is a **Recruiter**, so candidate access is role-scoped and
several specs skip for that account alone. The upload specs need `E2E_ADMIN_EMAIL`, because
approving a draft means assigning an applied role and a Recruiter only sees roles assigned to them.

**CV fixtures are generated, not committed, and never reused.** The PDFs carry invented people
with `.invalid` emails. `e2e/make-test-cvs.mjs` writes them by hand rather than pulling in a PDF
library, and the filenames matter: `CVParserService.ParseNameAndTitleFromFileName` reads
`First-Last-Title-Words.pdf`, so a numeric prefix would be parsed as the first name.

Since #93 the API refuses a CV whose bytes it already holds, matched by content hash against pending
drafts **and every approved candidate's CV**, which never goes away. So the upload specs call
`freshTestCvs()`, which writes a new set under `client/test-results/cvs/<uuid>/` with that UUID as a
salt in a PDF comment. The comment changes every file's hash and none of the text the parser reads, so
no two runs, and no two specs in one run, ever upload the same bytes. `npm run e2e:cvs` still writes an
unsalted set into `e2e/test-cvs/` for poking at by hand; the specs do not use it.

**Seed candidates through `e2e/seed.ts`.** `POST /api/candidates` only accepts a CV the caller
uploaded, so a spec cannot invent a stored file name. `seedCandidate` uploads a small unique PDF,
creates the candidate from it, and discards the leftover draft. `uploadDraft` does just the upload, for a spec that needs a pending draft owned by a given user.

Screenshots go under `client/test-results/screenshots` (gitignored); set `E2E_SHOT_DIR` to collect
them elsewhere.

**The upload specs write data** and do not clean it up: each run leaves drafts, and the approve
steps create candidates. Fine on a local dev database, worth knowing before pointing them anywhere
that matters.

## 5. LAN access (frontend only)
Other PCs on the network use the **frontend only**; the backend stays private behind the proxy.
- Vite is exposed via `server.host: true` in `vite.config.ts` (or `npm run dev -- --host`). It prints a `Network:` URL like `http://<your-ip>:5173`.
- The browser calls same-origin `/api`, which Vite proxies to `localhost:5134` — so **only port 5173** needs to be open.
- Windows firewall (admin), works on a Public network too:
  ```powershell
  New-NetFirewallRule -DisplayName "RecruitmentGorilla Web 5173" -Direction Inbound -Protocol TCP -LocalPort 5173 -Action Allow -Profile Any
  ```
- Add the LAN origin to `AllowedOrigins` in `appsettings.json` only if you bypass the proxy (normally not needed).

## Notes / gotchas
- **Stop the API before building or running migrations** (file lock on the exe).
- User secrets only load in the **Development** environment — run with `ASPNETCORE_ENVIRONMENT=Development`.
- Logs: `server/Recruitment.Gorilla.API/Logs/recruitment-gorilla.log` (+ console).
- Uploaded files: `server/Recruitment.Gorilla.API/Uploads/` (gitignored).
