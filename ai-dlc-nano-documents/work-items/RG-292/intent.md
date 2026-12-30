# Work in progress is saved or asked about, never dropped
- Source: issue #292 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/292
- Type: enhancement (priority medium)
## Request
- Ask before leaving a changed evaluation, profile edit, draft review or a running upload.
- Save evaluation drafts by themselves and say so.
## Decisions
- useBlocker needs a data router, so the app moves to createBrowserRouter
- Upload tabs and signing out ask too: they lose the same work without a change of page
- Autosave ten seconds after the first change, not after the last, or steady typing would never be saved
- A failed background refresh no longer replaces the interview or candidate page, which would drop the form
## Follow-ups
- client/ReadOnlyCandidateProfile - inline section edits are not covered by the unsaved-changes guard
