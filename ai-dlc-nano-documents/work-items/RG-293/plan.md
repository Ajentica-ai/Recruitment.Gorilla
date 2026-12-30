<!-- phase: DONE | branch: feature/RG-293/Route-code-splitting | tasks: 3/3
     base: 5778594 | updated: 2026-12-30
     next: PR review -->
# Plan: Download each page only when it is opened
## Tasks
- [x] pages/lazyPages.ts, PageArea and PageError
- [x] Preload from the sidebar
- [x] npm run analyze; measure; docs
## Tests (standard)
- Vitest: loading, failed download, every sidebar page can be preloaded
- The production build under /ats/ in a browser, with a missing file; the whole Playwright suite
