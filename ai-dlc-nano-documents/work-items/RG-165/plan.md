<!-- phase: DONE | branch: feature/RG-165/Weighted-interview-scorecard | tasks: 8/8
     base: 9c6dfdc | updated: 2026-12-30
     next: PR review; #267 is stacked on this branch -->
# Plan: Weighted rubric and scorecard
## Tasks
- [x] ScorecardCalculator and snapshot records, table tests incl. the mockup's 71.6
- [x] RubricDomain, RubricBand, snapshot columns; hand-edited migration, tested up and down on seeded old data
- [x] Rubric service: domains, validation, in-place update; no built-in 12-key fallback on save
- [x] Snapshot on submit; scorecard, scorecards and preview endpoints
- [x] Editor: domain weights, live total, Balance to 100, gates, move up/down
- [x] Evaluation form: strengths, concerns, red flags, next steps (all optional)
- [x] Scorecard page, radar, print fix, links from interview and report
- [x] Spec, ai-docs, user guide (and the line #15 made wrong); Playwright layout spec; run in the app
## Tests (high blast radius: data migration)
- the issue's acceptance list; migration on old rubrics, renamed ones, a deleted seed and a 61-character key
## Files
- server: Models, Services/Scoring, rubric and interview services, migration; client: rubric editor, form, ScorecardPage
