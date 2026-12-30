<!-- phase: DONE | branch: fix/RG-273/Upload-orphaned-files | tasks: 3/3
     base: 819237e | updated: 2026-12-30
     next: PR review -->
# Plan: A failed CV upload leaves no file behind
## Tasks
- [x] Failing tests first: long names, long parsed values, simulated save failure
- [x] Shared checks in CvFileIntake for upload and import
- [x] Delete the file when the draft cannot be saved; title saved with the draft; docs
## Tests (high blast radius: deletes files)
- names at the limit and over it, parsed values, a save that fails with its own uploads folder
