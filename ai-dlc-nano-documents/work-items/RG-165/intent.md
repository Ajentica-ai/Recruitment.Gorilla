# Weighted multi-domain rubric and interview scorecard
- Source: issue #165 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/165 (also assigned to tahmidsparrow)
- Type: feature
## Request
- Rubric sections become weighted domains with an optional gate; a pure calculator turns ratings into a score out of 100 and a band.
- The rubric is frozen onto the evaluation at submit, so later edits never change a past scorecard.
- Rubric editor for weights and gates, and a scorecard page as in the mockup.
## Decisions
- One PR or several? -> one, with a commit per phase
- Existing rubrics? -> even split over sections, old weights dropped; fail loudly on a key over 60 characters
- The issue's own decision table, formula, bands and rounding rule are followed as written.
## Assumptions
- Already done since the issue was written: one rubric resolver (#188), custom criteria in the report (#190), for-interview access (#201).
- /scorecard is the caller's own; /scorecards is every submitted one the caller may already read: Admin, the candidate's
  recruiter, a grantee, or a panelist after submitting.
- Submitting still needs every criterion rated. The calculator handles partly rated ones for the live preview.
- Existing rubrics get an even split over their sections; the old per-criterion weights never had an effect and are dropped.
- Evaluations submitted before this keep their ratings and show no score.
## Out of scope
- Everything the issue lists: transcript scores, CV claims, profile score, Placement and Confidence, PDF, candidate-level aggregate
