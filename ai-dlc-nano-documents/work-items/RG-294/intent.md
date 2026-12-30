# High-impact actions ask first
- Source: issue #294 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/294
- Type: enhancement (priority medium)
## Request
- Bulk approve, discard (one or many) and deactivating a user run on a single click.
## Decisions
- A confirm dialog for all four: the server cannot take a discard back, so an Undo message would promise too much
- The count covers pending drafts only, which is what the server acts on
- Activating a user does not ask
- A closing dialog keeps its words, or it fades out saying Approve 0 drafts
