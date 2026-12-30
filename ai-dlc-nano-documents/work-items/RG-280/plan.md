<!-- phase: DONE | branch: fix/RG-280/Personal-data-in-logs | tasks: 3/3
     base: 6e9a5ca | updated: 2026-12-30
     next: PR review -->
# Plan: No personal data in the log files
## Tasks
- [x] Ids or masked addresses in every log call
- [x] MaskedPatternLayout in log4net.config
- [x] LogFilePurge in HousekeepingWorker, off in the test host; docs
## Tests (high blast radius: deletes files)
- captured log of a real flow, the real log4net.config, retention on a scratch folder, Slack still gets the full address
