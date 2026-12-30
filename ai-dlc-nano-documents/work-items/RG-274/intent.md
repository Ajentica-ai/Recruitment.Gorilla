# Upload progress reaches only the uploader
- Source: issue #274 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/274
- Type: bug, security (priority high)
## Request
- No user can receive another user's upload progress.
- The uploader gets progress without joining a group.
## Decisions
- Events carry status only; the page already reads the candidate from the upload response
