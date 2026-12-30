# No personal data in the log files
- Source: issue #280 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/280
- Type: improvement, security (priority low)
## Request
- Log ids or masked addresses instead of names, emails and CV file names.
- Document rotation and retention.
## Decisions
- Retention? -> delete log files after 30 days, configurable (user confirmed)
- Mask addresses in the log output too, since error text can quote them
## Out of scope
- Names inside third-party error text
- The audit log, which keeps names on purpose
