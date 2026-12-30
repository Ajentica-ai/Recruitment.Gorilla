# Mutations refresh the lists that really show the data
- Source: issue #288 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/288
- Type: bug (priority low)
## Request
- Several mutations refresh keys no query uses, so the dashboard and lists stay out of date.
- Put every query key in one place.
## Decisions
- One queryKeys.ts used at every call site; a test fails on a key written by hand
- The unused job-openings key becomes the Jobs page and the openings list in Configuration, which show the rubric name
- Two pairs of keys for one endpoint each become one
