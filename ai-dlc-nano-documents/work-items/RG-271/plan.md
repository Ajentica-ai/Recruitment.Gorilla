<!-- phase: DONE | branch: fix/RG-271/Evaluation-save-errors | tasks: 3/3
     base: ade59f5 | updated: 2026-12-30
     next: PR review -->
# Plan: Saving an evaluation never ends in a 500
## Tasks
- [x] Failing tests first: limits, repeated key, parallel saves and submits
- [x] Lock before reading, completeness decided inside the lock
- [x] Character count in the form; docs
## Tests (high blast radius: concurrency)
- parallel first saves, double submit, two panelists at once, five rounds each; Vitest for the count
