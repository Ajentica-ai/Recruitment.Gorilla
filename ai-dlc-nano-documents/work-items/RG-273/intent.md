# A failed CV upload leaves no file behind
- Source: issue #273 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/273
- Type: bug (priority medium)
## Request
- 400 for a batch id, batch label or file name that is too long, before anything is stored.
- Parsed values fit their columns; a failed draft save removes the file.
## Decisions
- Cut names, titles and locations; leave out emails, phones and links that do not fit
## Out of scope
- The optional sweep of Uploads/: a mistake there could delete real CVs
