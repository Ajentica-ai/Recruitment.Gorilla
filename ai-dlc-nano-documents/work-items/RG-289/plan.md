<!-- phase: DONE | branch: fix/RG-289/Notifications-keyboard | tasks: 3/3
     base: aae255c | updated: 2026-12-30
     next: PR review -->
# Plan: The notifications panel works by keyboard and screen reader
## Tasks
- [x] Rows, Mark all read, Try again and the messages become menu items
- [x] Unread label; readable colours in both themes
- [x] Keyboard tests; axe and screenshots in a browser; docs
## Tests (standard)
- Vitest: Enter, ArrowDown, Enter opens the notification; focus after Mark all read
- axe on the list, empty and error states, light and dark
