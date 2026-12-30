# Spec: Candidate emails

**Status:** Implemented
**Date:** 2026-12-30
**Issue:** #15

## 1. Summary
Recruiters email candidates from the app: when their status changes, when an interview is booked, moved or cancelled, or
with a message they write. Admins edit the wording. The candidate page lists every email with its delivery status.

## 2. When an email is sent
| Template | Trigger | Who decides |
|---|---|---|
| Application received | candidate created, draft approved (one or in bulk) | sent by itself when the template is on |
| Technical assessment | status Technical Assessment | the "Email the candidate" box in Add status |
| Interview invitation | status Interview Scheduled, with a calendar invite | the box |
| Rejection | status Reject or Not Recommended | the box |
| Status update | any other status | the box |
| Interview invitation, "Updated:" | an interview is moved or its length changes | always, if the candidate was emailed an invitation |
| Interview cancelled | the interview is cancelled | always, if the candidate was emailed an invitation |

- **Every template starts off.** On means the box starts ticked; the recruiter can change it each time.
- `emailCandidate` missing from the status request means no email, so an older client never sends one.
- Interviews in the past send nothing (#263).
- Status comments and cancellation reasons are internal and never sent. Assessment task details are sent.
- Triggers run in the controllers after the change is saved, and never throw: an email problem cannot fail or undo it.

## 3. Data model (migration `AddCandidateEmails`)
- `CandidateEmailTemplates`: `Key` (PK), `Subject`, `Body` (plain text), `Enabled`, `UpdatedAt`, `UpdatedByUserId`. Six seeded rows.
- `CandidateEmails`: the candidate's record: template, address, subject and text as sent, sender, the interview and time
  it named, `OutboundEmailId` (set null on delete), `Status`, `SentAt`. Cascades with the candidate.
- Sending uses the outbox ([email-outbox-and-notification-api.md](email-outbox-and-notification-api.md)). While the
  outbox row exists it holds the delivery status. The purge copies the final status to `CandidateEmails` first.

## 4. API
| Method | Route | Auth |
|---|---|---|
| GET, PUT | `/api/config/candidate-emails`, `/{key}` | AdminOrAbove |
| GET | `/api/candidates/email-options` | CanWriteCandidate |
| GET, POST | `/api/candidates/{id}/emails` | CanWriteCandidate, 404 outside the caller's candidates |
| GET | `/api/candidates/{id}/emails/draft?template=` | same |
| POST | `/api/candidates/{id}/emails/{emailId}/resend` | same; Failed or Unknown only, and only the newest email about an interview |

## 5. Text rules (`Services/CandidateEmailTemplates.cs`)
- Merge tags: `{{candidate_name}}`, `{{role_title}}`, `{{recruiter_name}}`, plus `{{status}}`, `{{task_details}}`,
  `{{interview_datetime}}` and `{{interview_duration}}` where they apply. Saving a tag the template cannot fill is a 400.
- Bodies are plain text. Everything is HTML-encoded; web addresses become links. Subjects are forced to one line.
- Interview times are in UTC and say so. The calendar invite shows the reader's own time zone.
- Emails and calendar invites for candidates hold no link to the app, which is internal.

## 6. Limits
- The Notification API provider delivers only to its allowed domains, so candidates need an SMTP server. The Configuration
  tab says so when that provider, or no provider, is set up.
- "Sent" means the mail server accepted it. A later bounce goes to the From mailbox and is not shown, nor are replies.
