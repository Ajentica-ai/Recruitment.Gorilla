# Spec: Employee directory lookup for the referrer fields

**Status:** Implemented on our side, off until GorillaHR provides the API
**Date:** 2026-12-30
**Issue:** #157

Part 1 is the contract for the GorillaHR team, copied from the issue. Part 2 is what we built against it.

# Part 1: the API we are asking GorillaHR to build

## Service shape

| Property | Value |
|---|---|
| Transport | HTTPS only. No HTTP listener and no HTTP-to-HTTPS redirect, since we run with `AllowAutoRedirect = false` |
| Auth | `X-API-Key: <opaque key>` header on every call |
| Content type | `application/json; charset=utf-8`. No request bodies, every endpoint is a GET |
| CORS | **Do not emit any `Access-Control-Allow-*` headers.** We call server to server from ASP.NET Core. The browser never sees this host, and the key must be unusable from a browser even if it leaks |
| Versioning | Path prefix `/v1` |
| Key scope | Please issue a key scoped **`directory:read` only**, separate from the notification API key, so revoking one does not break the other |

`X-API-Key` rather than OAuth because it matches the notification API exactly, so our transport, our encrypted-secret storage, our admin settings screen and our origin-change guard all transfer with no new concepts. If GorillaHR later standardises on OAuth client credentials, that is a `/v2` conversation.

## Endpoints

| # | Method | Path | Purpose | Required |
|---|---|---|---|---|
| 1 | GET | `/v1/employees/search` | Typeahead by name, email or employee id | **Yes, hard dependency** |
| 2 | GET | `/v1/employees/{employeeId}` | Resolve one employee, including leavers | **Yes** |
| 3 | GET | `/v1/employees` | Full roster with paging and `updatedSince` | Optional |
| 4 | GET | `/v1/health` | Liveness, no auth | Optional |

## The employee resource

```json
{
  "employeeId": "AJ-00412",
  "fullName": "Nusrat Jahan",
  "workEmail": "nusrat.jahan@ajentica.ai",
  "jobTitle": "Senior Backend Engineer",
  "department": "Engineering",
  "status": "active",
  "exitDate": null,
  "updatedAt": "2026-10-01T09:12:44Z"
}
```

| Field | Type | Null | Notes |
|---|---|---|---|
| `employeeId` | string, max 64 | no | **The canonical, immutable, never-reused key.** Stable across name changes, email changes and department moves |
| `fullName` | string, max 200 | no | Display name as HR holds it |
| `workEmail` | string, max 200 | no | Company email. Must be unique among active employees |
| `jobTitle` | string, max 200 | yes | Shown as the dropdown subtitle, purely to tell two people with the same name apart |
| `department` | string, max 200 | yes | Same purpose |
| `status` | `"active"` or `"inactive"` | no | `inactive` covers resigned, terminated, retired. We do not want the reason |
| `exitDate` | ISO-8601 date | yes | Non-null only when `inactive`. Lets us render "no longer at Ajentica" |
| `updatedAt` | ISO-8601 UTC | no | Last change to this record, required for `updatedSince` on endpoint 3 |

### Fields we explicitly do not want

Please do not return, and please do not add later because it was easy: personal phone, personal email, home address, date of birth, national id, salary or band, cost centre, manager chain, emergency contact, photo or avatar URL, employment type, probation status.

We need exactly enough to let a recruiter pick the right person and to let a finance process identify them later for a bonus. Every extra field is PII we would then be caching, logging and storing for no benefit, and it widens the blast radius if the key ever leaks. If one of those fields is genuinely needed later, it should arrive as a new explicit scope rather than as an addition to this payload.

**Field tolerance:** our client ignores unknown fields, so additive changes within `/v1` are safe. Removing or renaming anything above is breaking.

## Endpoint 1: search (our hard dependency)

```
GET /v1/employees/search
```

| Param | Type | Default | Constraints | Meaning |
|---|---|---|---|---|
| `q` | string | none | 2 to 64 chars after trim | Free text. Should match a prefix or word-prefix of `fullName`, the local part or whole of `workEmail`, and `employeeId`. Case-insensitive and accent-insensitive |
| `email` | string | none | valid email | Exact-match alternative to `q`. Exactly one of `q` or `email` must be present. Used by our save-time verification and the optional backfill |
| `activeOnly` | boolean | `true` | | `false` includes leavers |
| `limit` | integer | `10` | 1 to 25 | Max results returned |

**Request**

```
GET /v1/employees/search?q=nus&activeOnly=true&limit=10 HTTP/1.1
Host: <directory host>
X-API-Key: <key>
Accept: application/json
```

**Response `200`**

```json
{
  "items": [
    {
      "employeeId": "AJ-00412",
      "fullName": "Nusrat Jahan",
      "workEmail": "nusrat.jahan@ajentica.ai",
      "jobTitle": "Senior Backend Engineer",
      "department": "Engineering",
      "status": "active",
      "exitDate": null,
      "updatedAt": "2026-10-01T09:12:44Z"
    },
    {
      "employeeId": "AJ-00987",
      "fullName": "Nusaiba Rahman",
      "workEmail": "nusaiba.rahman@ajentica.ai",
      "jobTitle": "People Operations Associate",
      "department": "People",
      "status": "active",
      "exitDate": null,
      "updatedAt": "2026-09-14T11:02:00Z"
    }
  ],
  "total": 2,
  "truncated": false
}
```

`total` is the number of matches found **before** `limit` was applied, and `truncated` is `total > items.length`, so our dropdown can say "showing 10 of 34, keep typing". A query matching nothing returns `200` with an empty `items` array, never `404`.

## Endpoint 2: resolve by id

```
GET /v1/employees/{employeeId}
```

No parameters. **This endpoint must return leavers.** A referral made in 2026 by someone who resigns in 2027 must still resolve in 2028, or the historical record loses its meaning.

```json
{
  "employeeId": "AJ-00412",
  "fullName": "Nusrat Jahan",
  "workEmail": "nusrat.jahan@ajentica.ai",
  "jobTitle": "Senior Backend Engineer",
  "department": "Engineering",
  "status": "inactive",
  "exitDate": "2027-03-31",
  "updatedAt": "2027-03-31T17:00:00Z"
}
```

| Situation | Expected response |
|---|---|
| Still employed | `200`, `status: "active"` |
| Has left | `200`, `status: "inactive"`, `exitDate` set. Record retained indefinitely |
| Id never existed | `404`, `{"error": "not_found"}` |
| Record permanently erased (data-subject request) | `410`, `{"error": "purged"}`, distinct from `404` so we can log a deliberate erasure rather than chase a data bug |

## Endpoint 3: full listing (optional)

```
GET /v1/employees?page=1&pageSize=100&activeOnly=true&updatedSince=2026-10-01T00:00:00Z&department=Engineering
```

`pageSize` 1 to 500, default 100. `updatedSince` returns records with `updatedAt >= updatedSince`, **including ones that became `inactive`**, so a delta consumer learns about leavers.

```json
{ "items": [], "page": 1, "pageSize": 100, "total": 1182, "hasMore": true, "generatedAt": "2026-10-13T06:00:00Z" }
```

**We do not depend on this.** A full listing pushes the whole directory's PII through our process, where search keeps the exposure proportional to what the recruiter actually typed. Build it only if it is trivial for you, or if you cannot offer a decent search and would rather we filter locally. We would use it for exactly two things: a one-off backfill of historical referrals, and possibly a nightly cache warm.

## Endpoint 4: health (optional)

```
GET /v1/health  ->  200 {"status": "ok", "version": "1.4.2"}
```

No auth, no PII. Powers our "Test connection" button without consuming directory quota, and lets our settings screen display the deployed version.

## Errors

Every non-2xx response carries the same body, where `error` is a stable machine code we switch on and `message` is human text for logs only:

```json
{ "error": "rate_limited", "message": "Too many requests. Retry after 30s." }
```

| Status | `error` | When |
|---|---|---|
| 400 | `invalid_request` | `q` too short, both `q` and `email` given, `limit` out of range |
| 401 | `invalid_api_key` | Missing or unknown key |
| 403 | `forbidden_scope` | Valid key without `directory:read` |
| 404 | `not_found` | Unknown `employeeId` |
| 410 | `purged` | Erased record |
| 429 | `rate_limited` | Quota exceeded. **Must include `Retry-After` in seconds** |
| 500 | `internal_error` | Unhandled |
| 503 | `unavailable` | Maintenance or dependency down, `Retry-After` appreciated |

We never surface a raw GorillaHR error string to a recruiter.

## Rate limits

Requested budget per key: **10 requests/second sustained, 20 burst, 100,000/day.**

What we do to stay well inside it, documented so you can hold us to it:

- Typeahead debounced at 300 ms and requires at least 2 characters.
- Our backend caches search results 60 s per normalised query, and single-employee resolves 15 min.
- Our backend is the only caller. Browsers never reach you.
- On a 429 or any 5xx we stop calling for 30 s rather than retrying in a loop.

## Versioning

Additive-only within `/v1`: new optional params, new response fields and new enum members are all fine, and we ignore unknown fields. Breaking changes (removing or renaming a field, changing a type or nullability, flipping a default, removing an endpoint) require `/v2`, with `/v1` kept alive for at least 90 days.

**The one thing that must never change is `employeeId`**, because we persist it against candidate records permanently. If the directory is ever re-keyed, that is a coordinated migration, not a release.

---

# Part 2: our side

## Behaviour
| Situation | What the recruiter sees |
|---|---|
| Not set up, or switched off (the default) | The three text inputs. Nothing mentions a directory |
| Available | A search. Picking someone fills name, email and employee ID together |
| No match | "No matching employee" and **Enter manually**, with what was typed as the name |
| Down, refused key, rate limited | The text inputs with a hint. The cause is shown only by the Test button |
| Goes down while results are on screen | The results stay, with the hint |
| Stored ID the directory does not know | The text inputs, filled as stored |
| Referrer has left | The stored details, plus "No longer at Ajentica" |

**No save ever depends on the directory.** No validation rule consults it, and it can only change `ReferenceSource`.

## Data (migration `AddHrDirectoryLookup`)
- `HrDirectorySettings`: one row, `Enabled`, `BaseUrl`, `ApiKeyEncrypted` (`SecretProtector`), `UpdatedAt`, `UpdatedByUserId`.
- `Candidates.ReferenceSource` varchar(20)?, and an index on `ReferenceEmployeeId`. Name and email stay as a snapshot from
  the day of the referral.

`ReferenceSource` is set by the server on create, on approval, and on an update that changes the referrer:

| Directory says | Value |
|---|---|
| Resolved and the email matches | `Directory` |
| Resolved with another email, or no answer | `DirectoryUnverified` |
| 404, 410, or no employee ID | `Manual` |

Null means not referred, or saved before this existed. An edit that leaves the referrer alone keeps the value, so an outage
cannot downgrade a confirmed referral.

## API
| Method | Route | Auth |
|---|---|---|
| GET | `/api/candidates/referrer-options?q=&limit=` | CanWriteCandidate |
| GET | `/api/candidates/referrer-options/{employeeId}` | CanWriteCandidate |
| GET, PUT | `/api/config/hr-directory` | SuperAdmin |
| POST | `/api/config/hr-directory/test` | SuperAdmin |

The lookups always answer 200 with `{ available, reason, items, truncated }`; `reason` is `not_configured`, `unavailable`,
`invalid_query` or null.

## Backend
- `HttpHrDirectoryTransport` never throws, unlike the email transport: every failure is a `DirectoryOutcome`. Timeout 5 s
  (`HrDirectory:TimeoutSeconds`), no redirects, answers over 1 MB are refused.
- `EmployeeDirectoryService` caches searches 60 s and employees 15 min in memory, and asks nothing for 30 s after a failure
  (longer when `Retry-After` says so, up to 5 min). Search terms are not logged.
- The address must be https. In Development only, `http://localhost` is accepted so the lookup can run against a local
  mock; the rule is checked again on every use, so such an address is ignored elsewhere. Changing the host needs the key again.
- Once a settings row exists it decides alone. The `HrDirectory` config section (`BaseUrl`, `ApiKey`) applies only without one.

## Switching it on
Configuration > Employee directory: enter the address and key, save, **Test saved connection**, then tick **Use the employee
directory**. No deploy is needed.

## Later
Backfill of old referrals by exact email match, and referral analytics by `ReferenceEmployeeId`.

# Open questions for GorillaHR

1. Is `employeeId` immutable and never reused, including for rehires? This decides whether the stored id is a safe permanent reference.
2. Are inactive records retained indefinitely, or is there a retention policy that eventually purges them?
3. Is `workEmail` unique across active employees? Our save-time verification and the backfill both assume so.
4. Will the directory key be separate from the notification API key? We assume yes and will store them separately.
5. Can search be accent-insensitive and match word prefixes, not just string prefixes, so "jahan" finds "Nusrat Jahan"?
6. Do you want our search terms excluded from your request logs? We are comfortable either way, but it should be a decision rather than an accident.
