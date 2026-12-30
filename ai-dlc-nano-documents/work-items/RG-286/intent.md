# Draft shortcuts leave typing alone and edits are never dropped silently
- Source: issue #286 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/286
- Type: bug (priority medium)
## Request
- Page-wide shortcuts must not act while typing or while a dialog is open.
- Ask before switching away from unsaved changes.
- Show the shortcuts somewhere.
## Decisions
- Shortcuts pause in every field, Ctrl+Enter included, as the issue asks
- A filter or refresh never replaces unsaved changes; they stay on screen instead of raising a question
- A referral is only sent with the approval, so it still counts as unsaved after Save Changes
- The approve guard is already there since #268, and so is its test
