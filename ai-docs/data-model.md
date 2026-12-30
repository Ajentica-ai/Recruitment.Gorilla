# Data Model

Entities live in `server/Recruitment.Gorilla.API/Models/`; mapping/constraints are in `server/Recruitment.Gorilla.API/Data/AppDbContext.cs`. Database: MySQL `RecruitmentGorilla`.

## Entities & relationships
```
Candidate 1───* CVFile          (cascade delete)
Candidate 1───* StatusHistory   (cascade delete)
User 1───* UserRole             (cascade delete; auth)
User 1───* Candidate            (Candidate.OwnerUserId, set null on delete)
RefreshToken    (standalone; auth)
StatusOption    (standalone lookup)
StatusOption 1───* StatusTransition (from/to lookup)
RoleAppliedOption (standalone lookup)  ── Candidate.RoleAppliedOptionId (restrict)
SkillOption       (standalone lookup)
Candidate *───* SkillOption  via CandidateSkill (cascade from Candidate, restrict on SkillOption)
Candidate 1───* Offer          (cascade delete)
Offer 1───* OfferApproval      (cascade delete)
```

### Candidate (`Candidates`)
The core profile. Holds a **denormalized `CurrentStatus`** for fast list queries, while the full history lives in `StatusHistory`.

| Field | Type | Notes |
|---|---|---|
| Id | int PK | auto |
| FullName | varchar(200) | required |
| Email | varchar(200) | required; used for duplicate detection |
| Phone | varchar(50) | nullable |
| CurrentTitle | varchar(200) | nullable |
| RelevantExperience | varchar(100) | **required** free text (e.g. "3 Years"); existing rows backfilled to "0 Years" by migration `AddCandidateRelevantExperience` |
| Skills | longtext | nullable; FULLTEXT index with Summary (#14) |
| Summary | longtext | nullable |
| LinkedInUrl | varchar(500) | nullable |
| GithubUrl | varchar(500) | nullable; auto-parsed from CV when present |
| PortfolioUrl | varchar(500) | nullable |
| AppliedRole | varchar(150) | nullable; legacy free-text role (kept for back-compat; forms now use RoleAppliedOptionId, and the client sends it as null, so it is empty for every UI-created candidate). **Never look a candidate's opening up through it**: the rubric and the role name in interview emails go through `RoleAppliedOptionId`, with this text used only when there is no link (#188) |
| RoleAppliedOptionId | int? FK → RoleAppliedOption | nullable; configured role the candidate is interviewing for |
| OwnerUserId | int? FK → User | nullable; set to the creating Recruiter's id for per-role scoping (SetNull on user delete). Legacy/admin-created rows are NULL |
| IsReferred | bool | default false |
| ReferenceName | varchar(200) | nullable; required when IsReferred |
| ReferenceEmail | varchar(200) | nullable; required (+valid) when IsReferred |
| ReferenceEmployeeId | varchar(100) | nullable; GorillaHR's employee ID when picked from the directory (#157). Indexed |
| ReferenceSource | varchar(20) | nullable; `Directory`, `DirectoryUnverified` or `Manual`, set by the server (#157). See [hr-employee-directory-referrer-lookup.md](specs/hr-employee-directory-referrer-lookup.md) |
| CurrentStatus | varchar(100) | required; mirrors latest StatusHistory.Status |
| BatchId | varchar(100) | nullable; links to upload batch |
| BatchName | varchar(255) | nullable; intake batch label (e.g. "Q3 Senior Engineering Intake") |
| CreatedAt / UpdatedAt | datetime | UTC |

> Reference fields are cleared server-side when `IsReferred` is false. The reference rule (name + valid email required when referred) is enforced on **both** create and update via `CandidateService.ValidateReference`. Distinct `AppliedRole` values are served from `GET /api/candidates/roles` for the role suggestions dropdown.

### CVFile (`CVFiles`)
One row per uploaded file. The physical file is on disk under `Uploads/` as `{GUID}{ext}`; the DB keeps the mapping and original name.

**Stored names are issued by the server, never accepted from a client.** `CVUploadController` names every upload `{GUID}{ext}`, and `UploadPaths` (`Services/UploadPaths.cs`) is the one place that defines that shape. Creating a candidate takes the stored name from the request body, so `CandidatesController.Create` checks it with `CandidateService.ValidateCvFileAsync` before saving: it must be a name the server issued, and it must belong to a draft in the caller's own scope (any draft for Admin+, otherwise the caller's own uploads). Every path built from a stored name, to serve, delete or hash a file, goes through `UploadPaths.Resolve`, which refuses anything that would land outside `Uploads/`. That second check holds even for a bad name already in the database.

| Field | Type | Notes |
|---|---|---|
| Id | int PK | |
| CandidateId | int FK → Candidate | cascade delete |
| OriginalFileName | varchar(500) | as uploaded |
| StoredFileName | varchar(500) | `{GUID}.pdf`/`.docx` on disk |
| FileType | varchar(10) | `"PDF"` or `"Word"` |
| FileSizeBytes | bigint | |
| ReadFromScan | bool | True when the file had no text layer and its fields were read from browser OCR text (#260). Default false. |
| FileHash | varchar(64)? | SHA-256 of the content (hex), indexed. Copied from the draft on approval. Null on rows stored before hashing existed until a same-size upload backfills it. |
| RawText | longtext? | The text read from the CV, for search (#14). FULLTEXT index. Null = not read yet, empty = nothing readable. `CandidateDrafts.RawText` holds it until approval. See [full-text-cv-search.md](specs/full-text-cv-search.md). |
| UploadedAt | datetime | |

**Duplicate CVs are blocked.** `CandidateDrafts.FileHash` holds the same hash. `POST /api/cvupload` returns **409** when an identical file is in a `Pending` draft or attached to a candidate (`CandidateDraftService.FindDuplicateUploadAsync`). Discarded drafts and deleted candidates do not block. The check is global, not owner-scoped, and its message names no candidate.

### CandidateEmail (`CandidateEmails`) and CandidateEmailTemplate (`CandidateEmailTemplates`)
Emails sent to a candidate, and the six editable texts they come from (#15). A `CandidateEmail` cascades with its candidate and points at its `OutboundEmail`, which is purged after 30 days; the purge first copies the final `Status` and `SentAt` here. See [candidate-emails.md](specs/candidate-emails.md).

### StatusHistory (`StatusHistories`)
**Append-only** audit log of status changes; never updated/deleted (except via candidate cascade). The timeline UI reads this newest-first.

| Field | Type | Notes |
|---|---|---|
| Id | int PK | |
| CandidateId | int FK → Candidate | cascade delete |
| Status | varchar(100) | required; selected from active workflow options when appended |
| Comment | text | nullable |
| TaskDetails | varchar(1000) | nullable; used for Technical Assessment |
| SubmissionUrl | varchar(1000) | nullable; used for Submission Received |
| InterviewAt | datetime | nullable; used for Interview Scheduled |
| ChangedAt | datetime | |
| ChangedBy | varchar(200) | required; admin name/email |
| InterviewId | int? FK → Interview | SetNull; set only on the **Interview Completed** entry to link it to the interview it summarizes (migration `AddInterviewCompletionLinkAndReschedule`) |

The `StatusHistoryDto` returned by the API carries `InterviewId` for both the **Interview
Scheduled** entry (resolved by matching `Interview.StatusHistoryId`) and the **Interview Completed**
entry (from the stored `InterviewId` column), so the timeline can link to `/interviews/:id`; the
scheduled entry additionally carries `Interviewers` (name list). A completed entry surfaces a **live,
structured** per-interviewer evaluation summary (`StatusHistoryDto.EvaluationSummaries`: name, overall
rating, recommendation, submitted date), resolved from the linked interview's submitted evaluations —
rendered as cards on the timeline, not stored on the row.

### AuditLog (`AuditLogs`)
**Append-only** "who changed what, when" (migration `AddAuditLog`; never updated/deleted). Written by `AuditService` at write points across the app. Fields: `Id`, `Timestamp` (UTC), `ActorUserId` (int?, null for anonymous/failed-login), `ActorName` (display name or attempted email), `Action` (dotted verb — `Candidate.Deleted`, `Auth.LoginFailed`, `User.PasswordReset`, `Role.Updated`, …), `EntityType`/`EntityId` (nullable), `Summary` (human one-liner), `Details` (optional JSON — **never** secrets). Indexes on `Timestamp`, `ActorUserId`, `(EntityType, EntityId)`. Queried (Admin+) via `GET /api/audit`. Contains PII (candidate names/emails) so access is Admin+ only.

### RefreshToken (`RefreshTokens`)
Server-side store for auth refresh tokens (rotation + revocation). Only the **SHA-256 hash** of the opaque token is stored. See [auth.md](auth.md).

| Field | Type | Notes |
|---|---|---|
| Id | int PK | |
| TokenHash | varchar(100) | unique index; SHA-256(token) base64 |
| Username | varchar(200) | holds the **user id** (string); refresh re-loads that user to rebuild claims |
| ExpiresAt / CreatedAt | datetime | |
| RevokedAt | datetime? | set on rotation or logout |
| ReplacedByTokenHash | varchar(100)? | rotation audit trail |
| IsActive | (computed) | `RevokedAt == null && now < ExpiresAt`; `[NotMapped]` via `Ignore` |

Indexed on `TokenHash` (unique) and `Username`. `HousekeepingWorker` deletes rows that expired or were revoked more than `Jwt:RefreshTokenRetentionDays` ago (30 by default, at least 1), at startup and then daily (#277).

### User (`Users`)
Application accounts. Login is by **email**. See [auth.md](auth.md).

| Field | Type | Notes |
|---|---|---|
| Id | int PK | |
| Name | varchar(200) | required; display name |
| Email | varchar(200) | required; **unique** index; login identifier |
| PasswordHash | varchar(400) | PBKDF2 `iterations.salt.hash` |
| MustChangePassword | bool | true after creation / admin reset; forces change on first login |
| IsActive | bool | default true; soft-deactivate (no hard delete) |
| CreatedByUserId | int? | self-reference to the creating admin (no FK constraint) |
| LastLoginAt | datetime? | set on successful login |
| CreatedAt / UpdatedAt | datetime | UTC |

### UserRole (`UserRoles`)
One row per role a user holds (a user may have several). Unique index `(UserId, Role)`; cascade-delete from User.

| Field | Type | Notes |
|---|---|---|
| Id | int PK | |
| UserId | int FK → User | cascade delete |
| Role | varchar(50) | one of `SuperAdmin`, `Admin`, `Recruiter`, `Interviewer` — hierarchy top→bottom (see `Auth/Roles.cs`; the former `Viewer` was renamed by migration `RenameViewerRoleToInterviewer`) |

### StatusOption (`StatusOptions`)
Lookup table for candidate status dropdown values. Candidate and history rows still store the status text so historical labels remain readable even if configuration changes later.

| Field | Type | Notes |
|---|---|---|
| Id | int PK | |
| Name | varchar(100) | required; unique |
| SortOrder | int | dropdown order |
| IsInitial | bool | allowed as an initial upload/review status |
| IsActive | bool | inactive options are hidden from dropdowns |
| CreatedAt | datetime | UTC |

### StatusTransition (`StatusTransitions`)
Lookup table for allowed movement from one status option to another. The UI hides statuses that are not valid next steps, and the API enforces the same rule.

| Field | Type | Notes |
|---|---|---|
| Id | int PK | |
| FromStatusOptionId | int FK → StatusOption | required |
| ToStatusOptionId | int FK → StatusOption | required |
| SortOrder | int | next-status dropdown order |
| IsActive | bool | inactive transitions are hidden/blocked |

Seed includes `Interview Completed → Interview Scheduled` (Id 31, migration
`AddInterviewCompletionLinkAndReschedule`) so a second interview round can be scheduled, and
`Interview Scheduled → Call for Interview` (Id 50, migration `AddInterviewLifecycle`) so a
**cancelled** booking returns the candidate somewhere they can be re-booked from. Note the two are
different things: Id 31 books another round *after* one finished, Id 50 is the cleanup after a
booking is called off. Moving a booking uses neither (see
[specs/interview-reschedule-and-cancel.md](specs/interview-reschedule-and-cancel.md)).

### RoleAppliedOption (`RoleAppliedOptions`), SkillOption (`SkillOptions`) & CandidateSourceOption (`CandidateSourceOptions`)
Admin-managed lookups (via the Configuration page / `/api/config/*`). Each: `Id`, `Name` (unique, ≤200), `SortOrder`, `IsActive`, `CreatedAt`, `UpdatedAt`. Inactive values are hidden from candidate forms but kept for history. All are seeded with starter values.

**`CandidateSourceOption`** records where a candidate came from (migration `AddCandidateSource`), seeded with employee referral, job board, LinkedIn, agency, careers page, direct sourcing, internal applicant, university/event and other. `Candidate.SourceOptionId` is a nullable `Restrict` FK plus a free-text `SourceDetail` (≤300) for the specific agency, campaign or board. Both are optional, and rows predating the feature keep `NULL` — so source reporting should treat "unset" as its own bucket rather than assume completeness. Note the older `Candidate.IsReferred` + reference fields overlap with the "Employee referral" source; both are kept for now rather than forcing a data migration.

**`RoleAppliedOption` doubles as a job opening.** An active role *is* an open position, and it carries optional posting metadata surfaced in the dashboard's "Active Job Openings" table (migration `AddJobOpeningFieldsToRoleAppliedOption`):

| Field | Type | Notes |
|---|---|---|
| Location | varchar(100) | nullable; must be an active `JobOpeningOption` of kind Location (validated; seeded Remote / Office / Hybrid / Contractual) |
| Department | varchar(100) | nullable; active `JobOpeningOption` of kind Department (seeded Engineering / Admin / HR) |
| Priority | varchar(20) | nullable; active `JobOpeningOption` of kind Priority (seeded High / Medium / Low; admins may add levels) |

The three fields stay plain text on the opening (no FK); an opening being edited may keep a value that was since deactivated.

### JobOpeningOption (`JobOpeningOptions`)
Admin-managed value lists for the opening's Location, Department and Priority (migration `AddJobOpeningOptions`, seeded with the original values). `Id`, `Kind` (`Location`/`Department`/`Priority`, ≤20), `Name` (≤200), `SortOrder`, `IsActive`, `CreatedAt`, `UpdatedAt`; unique on `(Kind, Name)`. Renaming a value rewrites the openings that use it in the same save; deleting a value still in use deactivates it instead.
| EndDate | datetime | **required** closing deadline (migration `RoleOptionEndDate`; existing rows backfilled to `CreatedAt + 30 days`). After it passes, the role's candidates are **locked** from profile edits + status changes until an Admin extends it |

Assigned **recruiters** are now a **many-to-many** via **`RoleRecruiter`** (`{ RoleAppliedOptionId, UserId }`, composite PK; cascade from both parents), replacing the old single `RecruiterUserId` FK (migration `RoleRecruitersManyToMany`, which copies existing assignments into the join). Every recruiter assigned to a role can access all candidates under it (see [auth.md](auth.md)).

`CreatedAt` is the (non-editable) **posted date**; the API also returns a computed **`Title`** (`"{Name} — {posted date}"`). Applicants per opening are **derived by role** (candidates whose `RoleAppliedOptionId` matches), not a stored count. There is no separate `JobOpening` table. **Delete is SuperAdmin-only** — a role with assigned candidates is soft-disabled (returns the candidate count) rather than removed.

### CandidateSkill (`CandidateSkills`)
Many-to-many join between `Candidate` and `SkillOption`. Composite PK `(CandidateId, SkillOptionId)`; cascade-delete from Candidate, restrict on SkillOption. Candidate forms select skills from active `SkillOptions` only (not creatable from the candidate form).

### Interview (`Interviews`)
Created when a candidate moves to **Interview Scheduled** (see `CandidateService.AddStatusAsync`). One per scheduling event.

| Field | Type | Notes |
|---|---|---|
| Id | int PK | |
| CandidateId | int FK → Candidate | cascade delete |
| StatusHistoryId | int? FK → StatusHistory | the "Interview Scheduled" entry; SetNull |
| ScheduledAt | datetime | the time the interview is booked for **now**; a reschedule moves it (the history entry's `InterviewAt` keeps what was first booked) |
| Status | varchar(20) | `Scheduled` \| `Cancelled`, default `Scheduled`. A string like `Offer.Status`; the non-null default backfilled existing rows (migration `AddInterviewLifecycle`). No `Completed` value: completion stays candidate-driven |
| ShareEarlierRoundsWithPanel | bool | default false (migration `AddInterviewShareEarlierRounds`, #187). The recruiter ticked "Share earlier rounds' evaluations with this panel": while set, each panelist holds `PanelAutoShare` grants on the earlier rounds (see `EvaluationAccessGrant`). A reschedule can change it; existing bookings read as false |
| Notes | varchar(4000)? | recruiter's note for the interviewers, editable on reschedule. Reads fall back to the creating `StatusHistory.Comment`, so pre-#173 interviews need no backfill |
| CalendarSequence | int | iCalendar `SEQUENCE` for this booking's UID; incremented on every reschedule/cancel because clients ignore a re-issued invite whose SEQUENCE has not grown |
| UpdatedAt | datetime? | set by a reschedule or cancel |
| UpdatedByUserId | int? FK → User | who last moved or cancelled it; SetNull |
| CreatedByUserId | int? FK → User | who scheduled it; SetNull |
| CreatedAt | datetime | UTC |

`CancelledAt` / `CancelledByUserId` / `CancellationReason` are deliberately **not** columns: they are
the latest `Cancelled` event's fields, and duplicating them guarantees drift.

### EvaluationAccessGrant (`EvaluationAccessGrants`)
A grant that lets one named user read a candidate's **submitted** interview evaluations they could not otherwise
see (epic #182; migration `AddEvaluationAccessGrants`, issue #183). Grantees read through `api/shared-evaluations`
(#184), decided only by `EvaluationAccess`.

| Field | Type | Notes |
|---|---|---|
| Id | int PK | |
| CandidateId | int FK → Candidate | cascade delete; index |
| InterviewId | int? FK → Interview | cascade delete; **null = all rounds of the candidate, future ones included** |
| GranteeUserId | int FK → User | cascade delete; index on `(GranteeUserId, RevokedAt)` |
| GrantedByUserId | int? FK → User | SetNull |
| Source | varchar(30) | `Manual` \| `PanelAutoShare` (created by `PanelAutoShareService` when a booking has `ShareEarlierRoundsWithPanel`, #187) |
| CreatedForInterviewId | int? FK → Interview | SetNull; set only by the panel auto-share (the new booking), so a panel change, the toggle or a cancel can revoke exactly what it created and nothing manual |
| Note | varchar(500)? | optional reason shown to the grantee |
| ExpiresAt | datetime? | optional, UTC |
| RevokedAt / RevokedByUserId | datetime? / int? FK → User | soft revoke (SetNull on the user), the row stays for audit |
| CreatedAt | datetime | UTC |

A grant is **active** when `RevokedAt is null && (ExpiresAt is null || ExpiresAt > now)` (`EvaluationAccessGrant.IsActive`).
Granting the same active `(CandidateId, InterviewId, GranteeUserId)` again refreshes its note and expiry instead of
inserting a duplicate; an expired or revoked row is history and a new one is inserted.

### InterviewEvent (`InterviewEvents`)
Append-only narrative of a booking's life (migration `AddInterviewLifecycle`, issue #173). Separate
from `StatusHistory`, which records the **candidate's** status and must not be re-asserted when only
the interview's date changes.

| Field | Type | Notes |
|---|---|---|
| Id | int PK | |
| InterviewId | int FK → Interview | cascade delete; index on `(InterviewId, CreatedAt)` |
| EventType | varchar(20) | `Scheduled` \| `Rescheduled` \| `Cancelled` |
| PreviousScheduledAt | datetime? | null on the opening `Scheduled` event |
| NewScheduledAt | datetime? | null on a `Cancelled` event |
| Reason | varchar(1000)? | required by the API on cancel, optional on a move |
| ActorUserId | int? FK → User | SetNull |
| ActorName | varchar(200) | denormalized exactly as `StatusHistory.ChangedBy` is, so the trace survives a user delete |
| CreatedAt | datetime | UTC |

A `Scheduled` event is written at creation time too, otherwise a reschedule has no origin to point
back to on the timeline.

### InterviewInterviewer (`InterviewInterviewers`)
Join assigning users as interviewers. Composite PK `(InterviewId, UserId)`; cascade from Interview, restrict on User. Assignment grants that user read access to the interview + candidate snapshot and the right to submit one evaluation.

### EvaluationReminder (`EvaluationReminders`)
Which overdue-evaluation reminders an interviewer has had for an interview (#202): `Count` and `LastSentAt`. Composite PK `(InterviewId, UserId)`; cascade from both Interview and User. Written by `EvaluationReminderService` so the reminder interval and maximum survive a restart; nothing else reads it.

### InterviewTypeOption (`InterviewTypeOptions`) & InterviewTag (`InterviewTags`)
Admin-managed lookup of interview type tags (Technical, HR, Managerial, 1st Level, 2nd Level, Final Round — seeded), managed on the Configuration page like Skills. `InterviewTypeOption`: `Id`, `Name` (unique, ≤200), `SortOrder`, `IsActive`, `CreatedAt`, `UpdatedAt` (migration `AddInterviewTypeOptions`). `InterviewTag` is the many-to-many join between `Interview` and `InterviewTypeOption` (composite PK `(InterviewId, InterviewTypeOptionId)`; cascade from Interview, restrict on the type option) — mirrors `CandidateSkill`. Tags are set on the schedule form and surfaced (by name) in `StatusHistoryDto.InterviewTags` and `InterviewDetailDto.InterviewTags`.

### InterviewEvaluation (`InterviewEvaluations`)
One interviewer's evaluation of one interview. Unique index `(InterviewId, InterviewerUserId)`; cascade from Interview, restrict on the interviewer User. **Draft until `IsSubmitted`; then locked** (API rejects further writes).

| Field | Type | Notes |
|---|---|---|
| Id | int PK | |
| InterviewId | int FK → Interview | cascade delete |
| InterviewerUserId | int FK → User | restrict |
| GeneralAssessment | text | nullable |
| Recommendation | varchar(20) | Recommended/Hold/Reject/Other |
| RecommendationOther | varchar(1000) | nullable; required (server-validated) when Recommendation = Other |
| OverallRating | int | 1–5, nullable |
| IsSubmitted / SubmittedAt | bool / datetime? | submit lock |
| CreatedAt / UpdatedAt | datetime | UTC |

### InterviewEvaluationItem (`InterviewEvaluationItems`)
Per-criterion score within an evaluation. Unique `(InterviewEvaluationId, CriterionKey)`; cascade from evaluation. `CriterionKey` is validated dynamically against the candidate's assigned role rubric (or the default system rubric); `Rating` 1–5 nullable; `Comment` varchar(1000) nullable. Empty items (no rating + no comment) are not persisted.

### EvaluationRubric (`EvaluationRubrics`) & RubricCriterion (`RubricCriteria`)
Scorecard template definitions that can be customized per Job Opening (`RoleAppliedOption.EvaluationRubricId`). Which rubric an interview uses is decided in one place, `EvaluationRubricService.ResolveAsync`: the candidate's opening by `RoleAppliedOptionId` (the legacy `AppliedRole` name only when there is no link), its rubric only if active **and** with criteria, else the default active rubric, else any active one. The rubric endpoint and evaluation validation both use it (#188).
- `EvaluationRubric`: `Id`, `Name` (unique, ≤200), `Description` (≤1000), `IsDefault`, `IsActive`, `CreatedAt`, `UpdatedAt`.
- `RubricDomain` (`RubricDomains`, #165): `Id`, `EvaluationRubricId` (FK, cascade), `Name` (≤150), `Weight` (a rubric's total 100), `SortOrder`, `GateMinAverage`?, `GateLabel`? (≤100).
- `RubricCriterion`: `Id`, `EvaluationRubricId` (FK, cascade), `RubricDomainId` (FK, cascade), `Key` (unique per rubric, ≤60), `Label` (≤200), `Hint` (≤500), `SortOrder` (within its domain).
- `RubricBand` (`RubricBands`): `Label` (≤60), `MinScore`, `SortOrder`, `IsGateFailureCap`. `EvaluationRubric` also has `HiringBar` and `StrongThreshold`.
- A submitted evaluation keeps its own copy of all this in `InterviewEvaluation.ScorecardSnapshotJson`, plus `ComputedScore`, `ComputedBand` and `GatesPassed`. See [weighted-multi-domain-scorecard.md](specs/weighted-multi-domain-scorecard.md).
- Earlier migrations insert the default 12-criterion rubric (`Id = 1`, `IsDefault = true`). Its criteria are not `HasData` in the model any more (#165), because admins edit and delete them.

### Offer (`Offers`)
*Lifecycle (#192): terms editable only in `Draft`; `Draft` -> `PendingApproval` (submit) -> `Approved` or back to `Draft` (rejected, kept visible by a `Rejected` `OfferApproval` row) -> `Extended` (from `Approved`, or from a `Draft` while no offer for the candidate has been rejected) -> `Accepted` / `Declined`. Any other move is refused with a 409; see `auth.md`. At most one offer per candidate is live (`Draft`, `PendingApproval`, `Approved` or `Extended`); a new one is allowed only after the last was `Declined`/`Accepted` (#193).*
Candidate job offer details, structured compensation package, and lifecycle status (`Draft`, `PendingApproval`, `Approved`, `Extended`, `Accepted`, `Declined`, `Withdrawn`).

| Field | Type | Notes |
|---|---|---|
| Id | int PK | auto |
| CandidateId | int FK → Candidate | cascade delete |
| JobTitle | varchar(200) | required |
| BaseSalary | decimal(18,2) | required; annual base compensation |
| Currency | varchar(10) | required; e.g. "USD", "EUR", "GBP" |
| Bonus | decimal(18,2) | nullable; signing or annual bonus |
| Equity | varchar(200) | nullable; stock options / RSUs |
| StartDate | date | nullable; a calendar day, no time or timezone (#283) |
| ExpirationDate | date | nullable; a calendar day. "In the past" is judged by the UTC day |
| Notes | varchar(2000) | nullable; terms and conditions |
| Status | varchar(50) | required; Draft / PendingApproval / Approved / Extended / Accepted / Declined / Withdrawn |
| CreatedByUserId | int FK → User | restrict |
| CreatedAt / UpdatedAt | datetime | UTC |
| ExtendedAt / RespondedAt | datetime? | UTC timestamps |
| DeclineReason | varchar(1000) | nullable; reason when status = Declined |

### OfferApproval (`OfferApprovals`)
Internal sign-off workflow for offers before candidate extension.

| Field | Type | Notes |
|---|---|---|
| Id | int PK | auto |
| OfferId | int FK → Offer | cascade delete |
| ApproverUserId | int FK → User | restrict |
| Status | varchar(50) | "Pending", "Approved", "Rejected" |
| Comment | varchar(1000) | nullable |
| ReviewedAt | datetime? | UTC |
| CreatedAt | datetime | UTC |

### Notification (`Notifications`)
Per-user in-app notification (e.g. interview assignment, offer approval request). `Id`, `UserId` (FK → User, cascade), `Title` varchar(200), `Message` varchar(500), `LinkUrl` varchar(300)? (client route), `IsRead` bool (index `(UserId, IsRead)`), `CreatedAt`. In-app, transactional email, and Slack DM all dispatched via `NotificationService.NotifyAsync` (see [backend.md](backend.md)).

### EmailSetting (`EmailSettings`)
Single-row (`Id = 1`) outbound email configuration, managed at Configuration → Email (SuperAdmin): one active `Provider` at a time. `Provider` varchar(16) (`Smtp`/`HttpApi`, default `Smtp`). SMTP fields: `Host` varchar(200), `Port` int, `User` varchar(200)?, `PasswordEncrypted` varchar(1000)? (base64(nonce|tag|ciphertext) via `SecretProtector`, never plaintext), `FromAddress` varchar(200), `UseStartTls` bool. HTTP notification API fields: `ApiBaseUrl` varchar(500)?, `ApiKeyEncrypted` varchar(1000)? (same `SecretProtector` pattern), `AllowedRecipientDomains` varchar(500)? (comma-separated; the API only delivers to these domains). Shared: `FromName` varchar(200) (the sender display name for either provider), `Enabled` bool, `UpdatedAt`, `UpdatedByUserId` int?. No row, or `Enabled=false`, means "not configured here": falls back to config, picked between the `Smtp`/`EmailApi` sections by `Email:Provider`.

### OutboundEmail (`OutboundEmails`)
One queued transactional email, the durable outbox `EmailService.SendAsync` writes to and `EmailOutboxProcessor` works off (see [backend.md](backend.md)), replacing an earlier in-memory queue that lost pending emails on restart. `Id` bigint, `Reference` char(36) unique (the idempotency key a future HTTP provider would recognize), `ToEmail` varchar(320), `ToName` varchar(200), `Subject` varchar(400), `HtmlBody` longtext, `CalendarFileName`/`CalendarMethod` varchar? + `CalendarContent` longtext? (the interview `.ics` invite, when there is one), `Status` varchar(16) (`Pending`/`Sending`/`Sent`/`Failed`/`Unknown`, see `OutboundEmailStatus`), `Provider` varchar(16)? (`Smtp` today), `Attempts` int, `NextAttemptAt` datetime, `LockedUntil` datetime? (claimed-by-a-worker marker; a past value after a crash means the row is picked up again), `NeedsStatusCheck` bool (unused by the SMTP-only path; reserved for a provider whose send can time out ambiguously), `LastError` varchar(1000)?, `ProviderMessageId` varchar(200)?, `CreatedAt`/`SentAt`?/`UpdatedAt`. Index on `(Status, NextAttemptAt)` (the processor's "what's due" query) and a unique index on `Reference`. The body is never exposed by the Configuration → Email delivery log API (`OutboundEmailDto`), only metadata.

### SlackSetting (`SlackSettings`)
Single-row (`Id = 1`) Slack bot configuration, managed at Configuration → Slack (SuperAdmin). `BotTokenEncrypted` varchar(1000)? (base64(nonce|tag|ciphertext) via `SecretProtector`, never plaintext), `Enabled` bool, `UpdatedAt`, `UpdatedByUserId` int?. No row, or `Enabled=false`, means "not configured here" — falls back to the `Slack:BotToken` config/user-secret.

### MaintenanceSetting (`MaintenanceSettings`)
Single-row (`Id = 1`) switch that makes the platform read-only: `Enabled` bool, `UpdatedAt`, `UpdatedByUserId` int?. No row means off. See [backend.md](backend.md#maintenance-mode).

### NotificationChannelSetting (`NotificationChannelSettings`)
Per-category routing for notification channels beyond in-app/email. `Category` varchar(64) (PK — one of `NotificationCategories`: `InterviewAssigned`, `EvaluationSubmitted`, `RecruiterAssigned`), `SlackEnabled` bool. A missing row means every extra channel is off for that category. Named generically so a future channel (e.g. Teams) can be added as another column rather than a parallel table.

## Key design rules
- **Status choices come from `StatusOptions`** and valid next steps come from `StatusTransitions`. Keep `Candidate.CurrentStatus` and `StatusHistory.Status` as strings for readable history and low-risk future edits. Seed includes `Uploaded → Call for Interview`.
- **Role/Skill values come from `RoleAppliedOptions`/`SkillOptions`** (configurable). Deleting a config value that's in use **soft-disables** it (IsActive=false) instead of hard-deleting. The legacy free-text `Candidate.AppliedRole`/`Candidate.Skills` columns are retained for back-compat but the UI uses the configured values.
- **CurrentStatus is denormalized** — whenever you append a `StatusHistory`, update `Candidate.CurrentStatus` and `UpdatedAt` in the same save (see `CandidateService.AddStatusAsync`).
- **Prerequisites are enforced by the API** for status changes: task/comment for Technical Assessment, submission link for Submission Received, interview date/time for Interview Scheduled, comment **and ≥1 submitted interviewer evaluation** for Interview Completed, comment for Reject/Discontinued, and required prior statuses for Code Review/Recommended.
- **Cascade deletes** are configured for CVFiles and StatusHistories. Deleting a candidate also removes its physical CV files from disk (`CandidateService.DeleteAsync`).
- **Schema changes go through EF migrations** — never hand-edit the DB. See [backend.md](backend.md) and [feature-playbook.md](feature-playbook.md).
- **The dashboard adds no tables.** `GET /api/dashboard` is a read-only aggregation over existing entities (Candidates, StatusHistories, RoleAppliedOptions, CandidateSkills), owner-scoped like the candidate list. See [backend.md](backend.md) / [frontend.md](frontend.md).
- **Interview access is by assignment, not ownership.** An `Interview` (and the candidate snapshot shown with it) is readable by its assigned interviewers **or** Admin+, deliberately bypassing recruiter owner-scoping. An evaluation is visible to its author and Admin+ only; it locks on submit. See the spec [specs/interview-assignment-and-evaluation.md](specs/interview-assignment-and-evaluation.md).
