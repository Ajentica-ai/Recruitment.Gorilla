# Spec: Weighted multi-domain scorecard

**Status:** Implemented
**Date:** 2026-12-30
**Issue:** #165

## 1. Summary
A rubric is a set of weighted domains, each with its criteria and an optional gate. Submitting an evaluation gives a score
out of 100 and a band, shown on a scorecard page. The rubric is frozen at submit, so a past scorecard never changes.

## 2. Scoring contract (`Services/Scoring/ScorecardCalculator.cs`)
```
average      = mean of the domain's rated criteria (1 to 5)
contribution = average / 5 * weight
score        = sum of contributions / sum of weights * 100, over the assessed domains
```
- **Rounding:** nothing is rounded before the end. The score is shown with one decimal, halves up.
- **Bands** come from the rounded score, so the number and the label always agree. Defaults: Strong Hire from 80, Hire 70,
  Lean Hire 60, Lean No Hire 50, No Hire 0. They are rows per rubric (`RubricBands`), not constants.
- **A failed gate** (domain average below its minimum) limits the band to the one marked `IsGateFailureCap`, Lean Hire. It
  never raises a band and never changes the score.
- **A domain with nothing rated** is left out of both sums. A gate on it is unknown, not failed.
- **Domain status:** Below bar under `HiringBar` (3.0), Strong from `StrongThreshold` (3.75), else Meets bar.
- Submitting requires every criterion rated, so partly rated results only appear in the preview.

## 3. Data (migration `AddWeightedScorecardDomainsAndSnapshots`)
- `RubricDomains` (name, weight, order, `GateMinAverage`, `GateLabel`), `RubricBands`, and `HiringBar` and
  `StrongThreshold` on the rubric. A criterion belongs to a domain; `SectionName` and `Weight` are gone. Keys are at most 60
  characters and unique in the whole rubric, because ratings are stored by key.
- On `InterviewEvaluations`: `ScorecardSnapshotJson` (`longtext`, not `json`, which would rewrite it), `SnapshotVersion`,
  `EvaluationRubricId`, the result (`ComputedScore`, `ComputedBand`, `GatesPassed`, `ScoredAt`) for queries, and the
  optional notes `Strengths`, `Concerns`, `RedFlags`, `NextSteps`.
- `Models/Scoring/ScorecardSnapshot.cs` is a file format. Never rename or remove a JSON name; add optional ones or a version.

The migration is written by hand:
- Each section becomes a domain with an even share of 100. Old weights are dropped; nothing read them.
- It assumes nothing about the seeded rows, which admins may have edited or deleted. For the same reason the default
  rubric's criteria are no longer `HasData` in the model.
- It stops before any change when a key is longer than 60 characters. Shorten the key in `RubricCriteria`, then
  run it again. No rating is lost: a key that long could never be saved with one.
- `Down()` restores the section names and order. The old weights come back as 1.

**Evaluations submitted before this are never backfilled.** Nobody knows what their rubric looked like, so they show their
ratings and no score (`isLegacy`).

## 4. API
| Method | Route | Who |
|---|---|---|
| GET | `/api/interviews/{id}/scorecard` | the caller's own, once submitted |
| GET | `/api/interviews/{id}/scorecards` | Admin+; a panelist after submitting; the candidate's recruiter; a grantee |
| POST | `/api/interviews/{id}/scorecard/preview` | an assigned interviewer; saves nothing |

Anyone else gets 404. The peer rule (#116) is `InterviewService.PeerEvaluations`, shared with the interview page, and is
checked before the recruiter and grantee rules. Cancelled interviews have no scorecards.

Rubric create and update take `domains` with their criteria. Weights must total 100, give or take 0.5. An update changes
rows in place, matched by id, else by name or key. Without any active rubric, saving an evaluation is a 400 that says so.

## 5. Frontend
- `RubricEditor`: weights with a running total and **Balance to 100**, gates, and move up / move down buttons.
- `ScorecardPage` (`/interviews/:id/scorecard?by=<user id>`) and `ScorecardBody`. The bars are CSS, not a chart; the fill
  and the hiring-bar marker share one scale. The radar needs 768px and three domains, and repeats the list for the eye only.
- `e2e/scorecard-layout.spec.ts` holds the layout and print checks.

## 6. Not built
Transcript scores, CV claim checks, the profile score, Placement, Confidence, a PDF, and a score across a candidate's rounds.
