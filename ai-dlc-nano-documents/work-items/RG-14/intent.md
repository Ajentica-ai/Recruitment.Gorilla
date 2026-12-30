# Full-text CV search and indexing
- Source: issue #14 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/14
- Type: feature
## Request
- Keep the text read from each CV at upload, index it, and search it from the candidates list.
- Keyword and boolean search over CV text, Skills and Summary, for new and historical CVs.
- Highlight the searched terms when the CV is opened from the candidate page.
## Decisions
- Store the text in a column or the file system? -> column only (CVFiles.RawText)
- Highlight where? -> a Document / Text switch in the CV viewer, Text first when opened from a search
- Finish of each issue -> commit, push, open a PR against the previous branch
## Assumptions
- Same search box and `search` parameter; it still finds name, email and phone.
- Words are ANDed; `OR`, `NOT` or `-word`, and "exact phrase" are supported.
- MySQL FULLTEXT skips words under 3 letters, stopwords and symbols, so C#, C++ and Go use LIKE.
- Text goes on the draft at upload and moves to the CVFile on approval.
- Existing CVs are read once by a background job. Old scans have no text layer and stay unsearchable.
- CV text has the same access rule as the CV file and is never part of list or detail responses.
## Out of scope
- Searching drafts, relevance ranking, server-side OCR
