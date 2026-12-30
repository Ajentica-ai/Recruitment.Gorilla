<!-- phase: DONE | branch: feature/RG-157/Referrer-employee-lookup | tasks: 6/6
     base: f7a739f | updated: 2026-12-30
     next: PR review; #165 is stacked on this branch -->
# Plan: Employee lookup for the referrer fields
## Tasks
- [x] HrDirectorySetting, index on ReferenceEmployeeId, ReferenceSource; migration
- [x] HrDirectoryClient (never throws, no redirects), settings service (encrypted key, origin-change guard), EmployeeDirectoryService (caches, pause after failure)
- [x] Endpoints: 2 lookups for recruiters, 3 settings routes for Super Admin; stamp ReferenceSource on create, update, approve
- [x] ReferrerLookupField (lookup and manual) at all four places; SearchableSelect gets 3 optional props
- [x] HR directory settings tab with Test
- [x] Spec with the contract for GorillaHR, ai-docs, user guide; run against a local mock
## Tests (standard, plus secrets and access)
- xUnit: every status, timeout, network error and bad JSON; cache call counts; key never returned; roles on 5 endpoints; saves with the directory off, down and at 500
- Vitest: both modes, each row of the degradation table, debounce, SearchableSelect unchanged elsewhere
## Files
- server: Models, Services, controllers, Program; client: ReferrerLookupField, SearchableSelect, four forms, settings tab
