# Candidate emails: templates, triggers and a sent log
- Source: issue #15 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/15
- Type: feature
## Request
- Admins edit email templates with merge tags in Configuration.
- Candidates are emailed on: application received, assessment, interview invitation (with calendar), status update, rejection.
- The candidate page shows every email sent, with delivery status. Records live in CandidateEmails.
## Decisions
- When are emails sent? -> a tick box in Add status, pre-ticked only for templates an admin switched on; Application Received sends by itself once on; all start off
- Time zone of interview times -> UTC, labelled
## Assumptions
- Sending goes through the existing outbox (retries, delivery log). CandidateEmails keeps its own copy, because the outbox is purged after 30 days.
- Fixed set of templates, plain text bodies; values are HTML-encoded. Unknown merge tags are refused on save.
- An invited candidate is also told when that interview moves or is cancelled. Back-dated interviews send nothing.
- The candidate's calendar invite has no link to the internal app.
- Anyone who can edit the candidate sees the log and can write a one-off email. Interviewers cannot.
- The HR Notification API provider only delivers to ajentica.ai, so candidate emails need SMTP; the settings tab says so.
## Out of scope
- Receiving replies, open/click tracking, attachments other than the calendar invite, bulk mailing
