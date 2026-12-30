# Spec: Full-text CV search

**Status:** Implemented
**Date:** 2026-12-30
**Issue:** #14

## 1. Summary
The text read from each CV is kept and indexed, so the candidates search finds people by anything in their CV, and the
CV viewer marks the searched terms.

## 2. Scope
**In scope:** storing the text at upload, import and approval; a one-off read of CVs stored earlier; keyword and boolean
search on `GET /api/candidates`; a Text view in the CV viewer.
**Out of scope:** searching drafts, relevance ranking, OCR on the server (an old scan has no text layer and stays
unsearchable until it is uploaded again).

## 3. Data model (migration `AddCvFullTextSearch`)
- `CVFiles.RawText` and `CandidateDrafts.RawText`, `longtext`, nullable. Null = not read yet, empty = nothing readable.
- FULLTEXT indexes on `CVFiles(RawText)` and `Candidates(Skills, Summary)`.
- `Candidates.Skills` and `Summary` are pinned to `longtext` in `AppDbContext`. Without that, indexing them makes EF
  shrink both to `varchar(255)`.
- The text is in the database only, not also in a file: MySQL can index only a column, and a second copy would have to
  be kept in step and deleted with the candidate.

## 4. Search rules (`Services/CandidateSearch.cs`)
| Input | Meaning |
|---|---|
| `react node` | both words (AND) |
| `react OR vue` | either; AND binds tighter than OR |
| `java NOT spring`, `java -spring` | without the word |
| `"machine learning"` | the exact phrase, also across a line break |
| `(react OR vue) python` | grouping |

- Operators are upper case. Malformed input is tolerated, never an error. At most 500 characters and 20 terms.
- A term matches name, email or phone anywhere in the value, or Skills, Summary and CV text from the beginning of a word.
- MySQL's full-text index leaves out words under 3 letters, stopwords and symbols. Those terms (`Go`, `C#`, `C++`,
  `node.js`) use a word-boundary `REGEXP` instead, so `Go` does not find Google. A term of one or two letters or digits
  also matches only the beginning of a word in the name, and no email.
- The client's `utils/searchTerms.ts` marks matches by the same rule. Change both together.

## 5. API
| Method | Route | Auth | Response |
|---|---|---|---|
| GET | `/api/candidates?search=` | unchanged | unchanged shape |
| GET | `/api/candidates/{id}/cv/{fileId}/text` | same rule as the CV file | `{ text }`; 404 when out of scope |

The text is never part of the list or detail response.

## 6. Existing CVs
`CvTextBackfillWorker` runs `CvTextBackfillService` once after each start. It reads rows whose `RawText` is null (CV files
and pending drafts). A damaged file becomes an empty string and is not retried. A missing file stays null and is retried
on the next start.

## 7. Tests
Search runs through `ApiFixture`, not `DbTestBase`: InnoDB adds rows to a full-text index at commit, so a rolled-back
transaction never finds anything.
