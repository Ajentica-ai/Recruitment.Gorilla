<!-- phase: DONE | branch: feature/RG-15/Candidate-emails | tasks: 7/7
     base: d091d10 | updated: 2026-12-30
     next: PR review; #157 is stacked on this branch -->
# Plan: Candidate emails
## Tasks
- [x] CandidateEmailTemplate (6 seeded, all off) and CandidateEmail entities, migration
- [x] Merge tag renderer and CandidateEmailService: preview, send, log, resend, delivery status kept past the outbox purge
- [x] Triggers: draft approval/create, Add status (assessment, interview, rejection, update), reschedule, cancel
- [x] Endpoints: templates under /api/config (Admin+), log/preview/send/resend under /api/candidates/{id}/emails
- [x] Client: Configuration tab with live preview, "Email the candidate" in Add status, Emails card and compose on the candidate page
- [x] Tests, then a run in the app (no fake SMTP: the app requires trusted TLS)
- [x] Spec, ai-docs, user guide
## Tests (high blast radius: mails people outside the company)
- xUnit: nothing sent while off or unticked, HTML encoding, unknown tags, each trigger, reschedule/cancel only if invited,
  a failed email never blocks a status change, scoping and role gates, purge keeps the status
- Vitest: template editor, Add status checkbox, email log
## Files
- server: Models, AppDbContext, Migrations, new CandidateEmailService, CandidateService, InterviewService, controllers
- client: ConfigurationPage + new tab, AddStatusModal, CandidateDetailPage, api.ts, types
