<!-- phase: DONE | branch: feature/RG-14/Full-text-CV-search | tasks: 8/8
     base: b610d9b | updated: 2026-12-30
     next: PR review; #15 is stacked on this branch -->
# Plan: Full-text CV search and indexing
## Tasks
- [x] Own commit: ForcedPasswordChangeTests expects 204, but #266 made change-password return 200; develop is red without it
- [x] RawText (longtext) on CVFile and CandidateDraft, FULLTEXT on CVFiles(RawText) and Candidates(Skills, Summary), migration
- [x] Parser returns the text; upload, JSON import, approve and create carry it to the CVFile
- [x] Background backfill for CVs stored before this change
- [x] Search parser (AND, OR, NOT, phrases, short/symbol terms) used by GET /api/candidates
- [x] GET /api/candidates/{id}/cv/{fileId}/text with the CV file's access rule
- [x] Client: search hint, q carried to the candidate page, highlighted terms in the CV viewer
- [x] Spec, ai-docs and user guide
## Tests (standard, plus access checks)
- xUnit: query parser table, search through the API on committed rows, owner scoping, text endpoint roles, backfill
- Vitest: highlighter, viewer, q carried through. Then upload, search and open once in the running app
## Files
- server: Models, AppDbContext, Migrations, CVParserService, CandidateService, CandidateDraftService, CandidatesController
- client: CandidatesPage, CandidateDetailPage, CvPreviewDialog, api.ts, types
