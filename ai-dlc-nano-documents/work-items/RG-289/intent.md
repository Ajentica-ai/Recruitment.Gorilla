# The notifications panel works by keyboard and screen reader
- Source: issue #289 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/289
- Type: bug (priority medium)
## Request
- Notifications and Mark all read cannot be reached with the keyboard.
- Unread rows need a label.
## Decisions
- Menu items rather than a popover: the issue asks for the arrow keys, and the bell already opens a menu
- Mark all read and Try again keep the panel open, so the result is visible
- axe ran from a copy outside the repo: no new dependency
