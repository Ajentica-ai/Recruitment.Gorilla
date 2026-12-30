import { useEffect, useMemo, useRef, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { isAxiosError } from 'axios';
import { getInterviewEvaluationRubric, previewScorecard, saveEvaluation } from '../services/api';
import { serverErrorMessage } from '@/lib/evaluationShares';
import EmptyState from './common/EmptyState';
import LoadingPanel from './common/Loading';
import { useToast } from './ToastStack';
import ConfirmModal from './common/ConfirmModal';
import SectionCard from './common/SectionCard';
import UnsavedChangesGuard from './common/UnsavedChangesGuard';
import {
  ALL_CRITERION_KEYS,
  EVALUATION_SECTIONS,
  RATING_SCALE,
  RECOMMENDATIONS,
  type CriteriaSection,
  type Criterion,
} from '../utils/evaluationCriteria';
import type { EvaluationItem, InterviewDetail, InterviewEvaluation } from '../types';
import { Label } from '@/components/ui/label';
import { Input } from '@/components/ui/input';
import { Button } from '@/components/ui/button';
import { Badge } from '@/components/ui/badge';
import { Textarea } from '@/components/ui/textarea';
import { NativeSelect } from '@/components/ui/native-select';
import { useReadOnly } from '@/maintenance/readOnly';
import { queryKeys } from '@/queryKeys';

type ItemMap = Record<string, { rating: number | null; comment: string }>;

/** The optional notes, one point per line (#165). */
const NOTES = [
  { key: 'strengths', label: 'Strengths' },
  { key: 'concerns', label: 'Concerns' },
  { key: 'redFlags', label: 'Red flags' },
  { key: 'nextSteps', label: 'Next steps' },
] as const;
type Notes = Record<(typeof NOTES)[number]['key'], string>;

/** Everything the interviewer enters. */
interface Entered {
  items: ItemMap;
  generalAssessment: string;
  notes: Notes;
  recommendation: string;
  recommendationOther: string;
  overallRating: string;
}

const enteredIn = (evaluation: InterviewEvaluation | null): Entered => ({
  items: buildItemMap(evaluation?.items ?? []),
  generalAssessment: evaluation?.generalAssessment ?? '',
  notes: {
    strengths: evaluation?.strengths ?? '',
    concerns: evaluation?.concerns ?? '',
    redFlags: evaluation?.redFlags ?? '',
    nextSteps: evaluation?.nextSteps ?? '',
  },
  recommendation: evaluation?.recommendation ?? '',
  recommendationOther: evaluation?.recommendationOther ?? '',
  overallRating: evaluation?.overallRating?.toString() ?? '',
});

/** What was entered, as text to compare: the same for a rating that was given and taken back as for none. */
const asText = (entered: Entered, criterionKeys: string[]) =>
  JSON.stringify([
    criterionKeys.map((key) => [entered.items[key]?.rating ?? null, entered.items[key]?.comment.trim() ?? '']),
    entered.generalAssessment.trim(),
    NOTES.map((n) => entered.notes[n.key].trim()),
    entered.recommendation,
    entered.recommendation === 'Other' ? entered.recommendationOther.trim() : '',
    entered.overallRating,
  ]);

/** How long after a change the draft is saved without asking (#292). */
const AUTOSAVE_MS = 10_000;

const buildItemMap = (items: EvaluationItem[]): ItemMap => {
  const map: ItemMap = {};
  for (const it of items) map[it.criterionKey] = { rating: it.rating, comment: it.comment ?? '' };
  return map;
};

const recLabel = (value: string | null) =>
  RECOMMENDATIONS.find((r) => r.value === value)?.label ?? value ?? '—';

const ratingTitle = (n: number) => RATING_SCALE.find((r) => r.value === n)?.label ?? `${n}`;

/* Per-section icons (inline SVG, currentColor). */
const SECTION_ICONS: Record<string, React.ReactNode> = {
  A: ( // graduation cap — background & education
    <svg viewBox="0 0 24 24" width="17" height="17" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden="true">
      <path d="M12 4 2 9l10 5 10-5-10-5zM6 11.5V16c0 1.5 2.7 3 6 3s6-1.5 6-3v-4.5M22 9v5" />
    </svg>
  ),
  B: ( // code brackets — technical skills
    <svg viewBox="0 0 24 24" width="17" height="17" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden="true">
      <path d="m8 6-6 6 6 6M16 6l6 6-6 6" />
    </svg>
  ),
  C: ( // chat bubble — soft skills & communication
    <svg viewBox="0 0 24 24" width="17" height="17" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden="true">
      <path d="M21 12a8 8 0 0 1-8 8H4l2-3a8 8 0 1 1 15-5z" />
    </svg>
  ),
  D: ( // heart — cultural fit & motivation
    <svg viewBox="0 0 24 24" width="17" height="17" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden="true">
      <path d="M12 21s-8-5.3-8-11a4.5 4.5 0 0 1 8-2.8A4.5 4.5 0 0 1 20 10c0 5.7-8 11-8 11z" />
    </svg>
  ),
};

const DefaultSectionIcon = (
  <svg viewBox="0 0 24 24" width="17" height="17" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden="true">
    <path d="M9 11l3 3L22 4" />
    <path d="M21 12v7a2 2 0 01-2 2H5a2 2 0 01-2-2V5a2 2 0 012-2h11" />
  </svg>
);

const ChevronIcon = ({ open }: { open: boolean }) => (
  <svg
    className={`eval-panel__chevron${open ? ' eval-panel__chevron--open' : ''}`}
    viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden="true"
  >
    <path d="m6 9 6 6 6-6" />
  </svg>
);

/** The part of a rubric the read-only view needs: a full rubric, or the criteria a report carries (#190). */
export interface RubricLike {
  criteria: { key: string; label: string; sectionName?: string | null; hint?: string | null }[];
}

/** Convert rubric criteria to sections */
const rubricToSections = (rubric?: RubricLike | null): CriteriaSection[] => {
  if (!rubric || !rubric.criteria || rubric.criteria.length === 0) {
    return EVALUATION_SECTIONS;
  }
  const map = new Map<string, Criterion[]>();
  for (const c of rubric.criteria) {
    const sec = c.sectionName || 'General';
    if (!map.has(sec)) map.set(sec, []);
    map.get(sec)!.push({
      key: c.key,
      label: c.label,
      hint: c.hint || '',
    });
  }
  return Array.from(map.entries()).map(([title, criteria], idx) => ({
    id: String.fromCharCode(65 + (idx % 26)),
    title,
    description: `Evaluation criteria for ${title}`,
    criteria,
  }));
};

/** Section stats from the current item map: rated count + average. */
const sectionStats = (section: CriteriaSection, itemMap: ItemMap) => {
  const ratings = section.criteria
    .map((c) => itemMap[c.key]?.rating)
    .filter((r): r is number => r != null);
  const avg = ratings.length > 0 ? ratings.reduce((a, b) => a + b, 0) / ratings.length : null;
  return { rated: ratings.length, total: section.criteria.length, avg };
};

const RatingDots = ({ rating }: { rating: number | null }) => (
  <span className="rating-dots" title={rating != null ? ratingTitle(rating) : 'Not rated'}>
    {[1, 2, 3, 4, 5].map((n) => (
      <span key={n} className={`rating-dot${rating != null && n <= rating ? ' rating-dot--filled' : ''}`} />
    ))}
    <span className="ml-1 text-[length:var(--text-sm)] text-muted-foreground">{rating ?? '—'}</span>
  </span>
);

/** Read-only rendering of a submitted (or other interviewer's) evaluation. */
export function EvaluationReadOnly({
  evaluation,
  rubric,
}: {
  evaluation: InterviewEvaluation;
  rubric?: RubricLike | null;
}) {
  const itemMap = buildItemMap(evaluation.items);
  const rubricSections = useMemo(() => rubricToSections(rubric), [rubric]);
  // A rating must never vanish because the rubric or the opening changed after scoring, or because the
  // caller had no rubric to hand (#190): any rated key the sections do not know is listed by its key.
  const sections = useMemo(() => {
    const known = new Set(rubricSections.flatMap((s) => s.criteria.map((c) => c.key)));
    const orphans = evaluation.items.filter(
      (it) => !known.has(it.criterionKey) && (it.rating != null || !!it.comment),
    );
    return orphans.length === 0
      ? rubricSections
      : [
          ...rubricSections,
          {
            id: 'OTHER',
            title: 'Other criteria',
            description: 'Ratings on criteria that are not part of the current rubric.',
            criteria: orphans.map((it) => ({ key: it.criterionKey, label: it.criterionKey, hint: '' })),
          },
        ];
  }, [rubricSections, evaluation.items]);

  return (
    <div>
      {sections.map((section) => (
        <div key={section.id} className={`eval-panel eval-panel--${section.id.toLowerCase()}`}>
          <div className="eval-panel__header">
            <span className="eval-panel__icon">{SECTION_ICONS[section.id] || DefaultSectionIcon}</span>
            <span className="eval-panel__title">{section.title}</span>
          </div>
          <div className="eval-panel__body pt-0">
            {section.criteria.map((c) => {
              const v = itemMap[c.key];
              return (
                <div key={c.key} className="eval-criterion">
                  <div className="flex justify-between items-center gap-2">
                    <span className="font-medium">{c.label}</span>
                    <RatingDots rating={v?.rating ?? null} />
                  </div>
                  {v?.comment && <div className="text-muted-foreground text-[length:var(--text-sm)] readonly-value mt-1">{v.comment}</div>}
                </div>
              );
            })}
          </div>
        </div>
      ))}
      <div className="mt-4">
        {evaluation.generalAssessment && (
          <div className="mb-2">
            <div className="text-muted-foreground text-[length:var(--text-sm)]">General assessment</div>
            <div className="readonly-value">{evaluation.generalAssessment}</div>
          </div>
        )}
        {NOTES.filter((n) => evaluation[n.key]).map((n) => (
          <div key={n.key} className="mb-2">
            <div className="text-muted-foreground text-[length:var(--text-sm)]">{n.label}</div>
            <div className="readonly-value">{evaluation[n.key]}</div>
          </div>
        ))}
        <div className="mb-2">
          <div className="text-muted-foreground text-[length:var(--text-sm)]">Final recommendation</div>
          <div>
            {recLabel(evaluation.recommendation)}
            {evaluation.recommendation === 'Other' && evaluation.recommendationOther
              ? `: ${evaluation.recommendationOther}`
              : ''}
          </div>
        </div>
        <div className="mb-2">
          <div className="text-muted-foreground text-[length:var(--text-sm)]">Overall rating</div>
          <RatingDots rating={evaluation.overallRating} />
        </div>
        {evaluation.isSubmitted && evaluation.submittedAt && (
          <p className="text-muted-foreground text-[length:var(--text-sm)] mb-0">
            Submitted {new Date(evaluation.submittedAt).toLocaleString()} by {evaluation.interviewerName}
          </p>
        )}
      </div>
    </div>
  );
}

/** What the server stores for a criterion comment and for the "Other" recommendation. */
const MAX_COMMENT = 1000;

/** Counts down once a field is nearly full, so a long comment is never cut off without a word. */
function CharacterCount({ value, max }: { value: string; max: number }) {
  if (value.length < max * 0.8) return null;
  return (
    <p className="mt-1 text-right text-[length:var(--text-xs)] text-muted-foreground" role="status">
      {value.length} / {max}
    </p>
  );
}

/** Tells whether the draft is safe, without a message popping up for every automatic save. */
function SaveNote({ state, savedAt }: { state: 'saving' | 'failed' | 'refused' | 'unsaved' | 'saved'; savedAt: number | null }) {
  const [now, setNow] = useState(Date.now);
  useEffect(() => {
    if (savedAt === null) return;
    setNow(Date.now());
    const timer = setInterval(() => setNow(Date.now()), 30_000);
    return () => clearInterval(timer);
  }, [savedAt]);

  const text = {
    saving: 'Saving…',
    failed: 'Could not save your draft. Trying again shortly.',
    refused: 'Your draft is not being saved. Select Save draft to see why.',
    unsaved: 'Unsaved changes',
    saved:
      savedAt === null
        ? null
        : now - savedAt < 60_000
          ? 'Saved just now'
          : `Saved at ${new Date(savedAt).toLocaleTimeString(undefined, { hour: '2-digit', minute: '2-digit' })}`,
  }[state];
  if (!text) return null;
  const problem = state === 'failed' || state === 'refused';
  return (
    <span
      className={`block text-[length:var(--text-sm)] ${problem ? 'text-[var(--danger-text)]' : 'text-muted-foreground'}`}
      role={problem ? 'alert' : undefined}
    >
      {text}
    </span>
  );
}

/** Editable evaluation form for the assigned interviewer; locks once submitted. */
export default function EvaluationForm({
  interviewId,
  evaluation,
  briefing,
}: {
  interviewId: number;
  evaluation: InterviewEvaluation | null;
  /**
   * Pre-interview briefing notes injected between the card header and the form.
   * Rendered here so it scrolls with the form, keeping the action buttons docked.
   */
  briefing?: React.ReactNode;
}) {
  const queryClient = useQueryClient();
  const { addToast } = useToast();
  const [confirmSubmit, setConfirmSubmit] = useState(false);
  const [showErrors, setShowErrors] = useState(false);

  // A 404 means no rubric exists at all, so there is nothing to rate against and the server refuses every save. Any
  // other failure is not "no rubric", and can be retried.
  const rubricQuery = useQuery({
    queryKey: queryKeys.interviews.rubric(interviewId),
    queryFn: () => getInterviewEvaluationRubric(interviewId),
    retry: false, // a failure shows the error panel straight away, and its Retry button tries again
  });
  const rubric = rubricQuery.data;
  const noRubricExists = isAxiosError(rubricQuery.error) && rubricQuery.error.response?.status === 404;

  const sections = useMemo(() => rubricToSections(rubric), [rubric]);

  const allCriterionKeys = useMemo(
    () => sections.flatMap((s) => s.criteria.map((c) => c.key)),
    [sections]
  );

  // What the server has. Starts as what it sent, and follows every save.
  const [saved, setSaved] = useState<Entered>(() => enteredIn(evaluation));
  const [savedAt, setSavedAt] = useState<number | null>(null);
  const [items, setItems] = useState(saved.items);
  const [generalAssessment, setGeneralAssessment] = useState(saved.generalAssessment);
  const [notes, setNotes] = useState(saved.notes);
  const [recommendation, setRecommendation] = useState(saved.recommendation);
  const [recommendationOther, setRecommendationOther] = useState(saved.recommendationOther);
  const [overallRating, setOverallRating] = useState(saved.overallRating);
  const entered: Entered = { items, generalAssessment, notes, recommendation, recommendationOther, overallRating };
  const [openSections, setOpenSections] = useState<Record<string, boolean>>(() =>
    Object.fromEntries(sections.map((s) => [s.id, true]))
  );

  const submitted = evaluation?.isSubmitted ?? false;

  const payload = useMemo(
    () => ({
      generalAssessment: generalAssessment.trim() || null,
      recommendation: recommendation || null,
      recommendationOther: recommendation === 'Other' ? recommendationOther.trim() || null : null,
      overallRating: overallRating ? Number(overallRating) : null,
      strengths: notes.strengths.trim() || null,
      concerns: notes.concerns.trim() || null,
      redFlags: notes.redFlags.trim() || null,
      nextSteps: notes.nextSteps.trim() || null,
      // Only the keys on screen: a stale key (an older rubric, a changed opening) cannot be seen or cleared
      // by the user and the server refuses it as unknown, which made every later save fail (#191).
      items: Object.entries(items)
        .filter(([criterionKey]) => allCriterionKeys.includes(criterionKey))
        .map(([criterionKey, v]) => ({
          criterionKey,
          rating: v.rating,
          comment: v.comment.trim() || null,
        })),
    }),
    [generalAssessment, notes, recommendation, recommendationOther, overallRating, items, allCriterionKeys]
  );

  // Asked for only when the confirm dialog opens. Nice to know, so a failure shows nothing and never blocks submitting.
  const { data: preview } = useQuery({
    queryKey: queryKeys.interviews.scorecardPreview(interviewId, payload.items),
    queryFn: () => previewScorecard(interviewId, payload.items),
    enabled: confirmSubmit,
    retry: false,
    gcTime: 0,
  });

  // One save at a time, in order: an automatic one that arrives late must not undo a newer one.
  const oneAtATime = { id: `evaluation-${interviewId}` };

  const mutation = useMutation({
    scope: oneAtATime,
    mutationFn: (save: { submit: boolean; payload: typeof payload; sent: Entered }) =>
      saveEvaluation(interviewId, { ...save.payload, submit: save.submit }),
    onSuccess: (_data, { submit, sent }) => {
      setSaved(sent);
      setSavedAt(Date.now());
      autosave.reset(); // It may have given up. It works again now.
      void queryClient.invalidateQueries({ queryKey: queryKeys.interviews.detail(interviewId) });
      void queryClient.invalidateQueries({ queryKey: queryKeys.interviews.mine });
      void queryClient.invalidateQueries({ queryKey: queryKeys.interviews.myHistory });
      void queryClient.invalidateQueries({ queryKey: queryKeys.evaluations.reports });
      void queryClient.invalidateQueries({ queryKey: queryKeys.dashboard.all });
      void queryClient.invalidateQueries({ queryKey: queryKeys.interviews.scorecards(interviewId) });
      addToast(submit ? 'Evaluation submitted.' : 'Draft saved.');
      setConfirmSubmit(false);
    },
    onError: (err) => addToast(serverErrorMessage(err, 'Could not save the evaluation.'), 'danger'),
  });
  const save = (submit: boolean) => mutation.mutate({ submit, payload, sent: entered });

  // ----- Saving by itself (#292) -----
  const unsaved = !submitted && !!rubric && asText(entered, allCriterionKeys) !== asText(saved, allCriterionKeys);
  // The server refuses "Other" without the text, so wait for that instead of failing every ten seconds.
  const waitingForText = recommendation === 'Other' && !recommendationOther.trim();

  const onScreen = useRef(false);
  useEffect(() => {
    onScreen.current = true;
    return () => { onScreen.current = false; };
  }, []);

  const autosave = useMutation({
    scope: oneAtATime,
    mutationFn: (draft: { payload: typeof payload; sent: Entered }) => saveEvaluation(interviewId, { ...draft.payload, submit: false }),
    onSuccess: (result, { sent }) => {
      setSaved(sent);
      setSavedAt(Date.now());
      // Put the draft in the cached page instead of loading it again every ten seconds. Coming back must show it.
      const page = queryKeys.interviews.detail(interviewId);
      if (onScreen.current) queryClient.setQueryData<InterviewDetail>(page, (cached) => cached && { ...cached, myEvaluation: result });
      // The form is gone, and perhaps its owner too: whoever opens the interview next loads their own.
      else queryClient.removeQueries({ queryKey: page, type: 'inactive' });
      void queryClient.invalidateQueries({ queryKey: queryKeys.interviews.mine });
      void queryClient.invalidateQueries({ queryKey: queryKeys.interviews.myHistory });
    },
  });
  // Submitted in another tab, cancelled, or no longer on the panel: trying again cannot help. Saving by hand says why.
  const refusal = isAxiosError(autosave.error) ? autosave.error.response?.status : undefined;
  const gaveUp = refusal !== undefined && refusal >= 400 && refusal < 500 && refusal !== 408 && refusal !== 429;

  // The timer runs from the first change and is not restarted by the next one, or steady typing would never be saved.
  const latest = useRef({ payload, sent: entered });
  useEffect(() => {
    latest.current = { payload, sent: entered };
  });
  const busy = mutation.isPending || autosave.isPending;
  // Waits out maintenance mode, and saves what was typed once that is over.
  const readOnly = useReadOnly();
  const due = unsaved && !readOnly && !waitingForText && !confirmSubmit && !busy && !gaveUp;
  const { mutate: autosaveNow, submittedAt: lastTry } = autosave;
  useEffect(() => {
    if (!due) return;
    const timer = setTimeout(() => autosaveNow(latest.current), AUTOSAVE_MS);
    return () => clearTimeout(timer);
    // `lastTry` starts the wait again after every attempt, also one that was over before the page was drawn.
  }, [due, autosaveNow, lastTry]);

  if (submitted && evaluation) {
    return (
      <SectionCard
        title="Your evaluation"
        actions={
          <div className="flex items-center gap-2">
            {rubric && (
              <Badge variant="neutral">Rubric: {rubric.name}</Badge>
            )}
            <Badge variant="success">Submitted</Badge>
          </div>
        }
      >
        {briefing}
        <EvaluationReadOnly evaluation={evaluation} rubric={rubric} />
      </SectionCard>
    );
  }

  // Never show the built-in criteria while the real rubric is still loading, or when it could not be
  // loaded: a quick click would store keys the server then refuses (#191).
  if (rubricQuery.isLoading) {
    return (
      <SectionCard className="eval-form-card" title="Interview evaluation">
        <LoadingPanel label="Loading the evaluation form…" />
      </SectionCard>
    );
  }
  if (noRubricExists) {
    return (
      <SectionCard className="eval-form-card" title="Interview evaluation">
        <EmptyState
          title="No evaluation rubric is set up"
          description="Ask an Admin to add one in Configuration. The form appears here once there is one."
        />
      </SectionCard>
    );
  }
  if (rubricQuery.isError) {
    return (
      <SectionCard className="eval-form-card" title="Interview evaluation">
        <EmptyState
          variant="error"
          title="Couldn't load the evaluation form"
          description="The criteria for this interview could not be loaded, so nothing can be saved yet."
          action={<Button onClick={() => void rubricQuery.refetch()}>Retry</Button>}
        />
      </SectionCard>
    );
  }

  const setItem = (key: string, patch: Partial<{ rating: number | null; comment: string }>) =>
    setItems((prev) => ({
      ...prev,
      [key]: { rating: prev[key]?.rating ?? null, comment: prev[key]?.comment ?? '', ...patch },
    }));

  const toggleSection = (id: string) =>
    setOpenSections((prev) => ({ ...prev, [id]: !(prev[id] ?? true) }));

  const totalCriteriaCount = allCriterionKeys.length || ALL_CRITERION_KEYS.length;
  const ratedCount = allCriterionKeys.filter((k) => items[k]?.rating != null).length;
  const allRated = ratedCount === totalCriteriaCount;
  const otherMissing = recommendation === 'Other' && !recommendationOther.trim();
  const recommendationMissing = !recommendation;
  const overallMissing = !overallRating;

  const onSubmitClick = () => {
    if (!allRated) {
      setShowErrors(true);
      addToast(`Please rate all ${totalCriteriaCount} evaluation criteria before submitting.`, 'danger');
      return;
    }
    if (recommendationMissing) {
      setShowErrors(true);
      addToast('Please select a final recommendation.', 'danger');
      return;
    }
    if (otherMissing) {
      setShowErrors(true);
      addToast('Please specify the recommendation for "Other".', 'danger');
      return;
    }
    if (overallMissing) {
      setShowErrors(true);
      addToast('Please select an overall rating.', 'danger');
      return;
    }
    setConfirmSubmit(true);
  };

  return (
    <SectionCard
      className="eval-form-card"
      title="Interview evaluation"
      actions={
        <div className="flex items-center gap-2">
          {rubric && (
            <Badge variant="neutral" title={rubric.description || undefined}>
              {rubric.name}
            </Badge>
          )}
          <span className={`eval-progress__count${showErrors && !allRated ? ' eval-progress__count--invalid' : ''}`}>
            Rated {ratedCount} of {totalCriteriaCount}
            <span className="required-star" aria-hidden="true">*</span>
          </span>
        </div>
      }
    >
      <UnsavedChangesGuard
        when={unsaved}
        message="Your latest ratings and comments have not been saved yet. Stay and select Save draft to keep them."
      />
      {briefing}

      <div
        className="eval-progress__bar"
        role="progressbar"
        aria-label="Criteria rated"
        aria-valuenow={ratedCount}
        aria-valuemin={0}
        aria-valuemax={totalCriteriaCount}
      >
        <div
          className="eval-progress__fill"
          style={{ width: `${totalCriteriaCount > 0 ? (ratedCount / totalCriteriaCount) * 100 : 0}%` }}
        />
      </div>

      <div className="eval-form-card__scroll">
        {sections.map((section) => {
          const open = openSections[section.id] ?? true;
          const stats = sectionStats(section, items);
          return (
            <div key={section.id} className={`eval-panel eval-panel--${section.id.toLowerCase()}`}>
              <button
                type="button"
                className="eval-panel__header"
                onClick={() => toggleSection(section.id)}
                aria-expanded={open}
                aria-controls={`eval-body-${section.id}`}
              >
                <span className="eval-panel__icon">{SECTION_ICONS[section.id] || DefaultSectionIcon}</span>
                <span className="eval-panel__titles">
                  <span className="eval-panel__title block">{section.title}</span>
                  <span className="eval-panel__hint">{section.description}</span>
                </span>
                <span className="eval-panel__meta">
                  <span className="eval-panel__count">
                    {stats.rated}/{stats.total} rated{stats.avg != null ? ` · avg ${stats.avg.toFixed(1)}` : ''}
                  </span>
                  <ChevronIcon open={open} />
                </span>
              </button>
              {open && (
                <div id={`eval-body-${section.id}`}>
                  <div className="eval-panel__body">
                    {section.criteria.map((c) => {
                      const v = items[c.key];
                      return (
                        <div key={c.key} className="eval-criterion">
                          <div className="eval-criterion__head">
                            <div className="eval-criterion__label">
                              <div className="eval-criterion__name">{c.label}</div>
                              {c.hint && <div className="eval-criterion__hint">{c.hint}</div>}
                            </div>
                            <div
                              className={`rating-group${showErrors && v?.rating == null ? ' rating-group--invalid' : ''}`}
                              role="radiogroup"
                              aria-label={`Rating for ${c.label}`}
                            >
                              {RATING_SCALE.map((r) => {
                                const selected = v?.rating === r.value;
                                return (
                                  <button
                                    key={r.value}
                                    type="button"
                                    role="radio"
                                    aria-checked={selected}
                                    title={r.label}
                                    className={`rating-btn${selected ? ' rating-btn--active' : ''}`}
                                    onClick={() =>
                                      setItem(c.key, { rating: selected ? null : r.value })
                                    }
                                  >
                                    <span className="rating-btn__val">{r.value}</span>
                                  </button>
                                );
                              })}
                            </div>
                          </div>
                          <Input
                            className="h-[var(--control-h-sm)] text-[length:var(--text-sm)] mt-2 eval-criterion__comment"
                            placeholder="Optional notes or examples…"
                            value={v?.comment ?? ''}
                            onChange={(e) => setItem(c.key, { comment: e.target.value })}
                            maxLength={MAX_COMMENT}
                          />
                          <CharacterCount value={v?.comment ?? ''} max={MAX_COMMENT} />
                        </div>
                      );
                    })}
                  </div>
                </div>
              )}
            </div>
          );
        })}

        <div className="eval-summary">
          <h4 className="eval-summary__title">Overall evaluation</h4>

          <div className="mb-4">
            <Label htmlFor="eval-general">General assessment</Label>
            <Textarea
              id="eval-general"
              rows={3}
              placeholder="Summary of the interview, candidate's key strengths and concerns…"
              value={generalAssessment}
              onChange={(e) => setGeneralAssessment(e.target.value)}
              maxLength={2000}
            />
          </div>

          <div className="mb-4 grid gap-4 md:grid-cols-2">
            {NOTES.map((n) => (
              <div key={n.key}>
                <Label htmlFor={`eval-${n.key}`}>{n.label}</Label>
                <Textarea
                  id={`eval-${n.key}`}
                  rows={3}
                  placeholder="Optional, one point per line"
                  value={notes[n.key]}
                  onChange={(e) => setNotes((prev) => ({ ...prev, [n.key]: e.target.value }))}
                  maxLength={2000}
                />
              </div>
            ))}
          </div>

          <div className="grid grid-cols-12 gap-4 mb-4">
            <div className="col-span-12 md:col-span-6">
              <Label htmlFor="eval-rec">
                Final recommendation <span className="required-star" aria-hidden="true">*</span>
              </Label>
              <NativeSelect
                id="eval-rec"
                value={recommendation}
                onChange={(e) => setRecommendation(e.target.value)}
                aria-invalid={showErrors && recommendationMissing || undefined}
              >
                <option value="">Select a recommendation…</option>
                {RECOMMENDATIONS.map((r) => (
                  <option key={r.value} value={r.value}>
                    {r.label}
                  </option>
                ))}
              </NativeSelect>
              {showErrors && recommendationMissing && (
                <p className="text-[length:var(--text-sm)] text-[var(--danger-text)]">Recommendation is required to submit.</p>
              )}
            </div>

            <div className="col-span-12 md:col-span-6">
              <Label htmlFor="eval-overall">
                Overall rating <span className="required-star" aria-hidden="true">*</span>
              </Label>
              <NativeSelect
                id="eval-overall"
                value={overallRating}
                onChange={(e) => setOverallRating(e.target.value)}
                aria-invalid={showErrors && overallMissing || undefined}
              >
                <option value="">Select an overall rating…</option>
                {RATING_SCALE.map((r) => (
                  <option key={r.value} value={r.value}>
                    {r.label}
                  </option>
                ))}
              </NativeSelect>
              {showErrors && overallMissing && (
                <p className="text-[length:var(--text-sm)] text-[var(--danger-text)]">Overall rating is required to submit.</p>
              )}
            </div>

            {recommendation === 'Other' && (
              <div className="col-span-12">
                <Label htmlFor="eval-rec-other">
                  Please specify <span className="required-star" aria-hidden="true">*</span>
                </Label>
                <Input
                  id="eval-rec-other"
                  value={recommendationOther}
                  onChange={(e) => setRecommendationOther(e.target.value)}
                  placeholder="e.g., Hold for senior position, Consider for different team…"
                  aria-invalid={showErrors && otherMissing || undefined}
                  maxLength={MAX_COMMENT}
                />
                <CharacterCount value={recommendationOther} max={MAX_COMMENT} />
                {showErrors && otherMissing && (
                  <p className="text-[length:var(--text-sm)] text-[var(--danger-text)]">Please specify the recommendation.</p>
                )}
              </div>
            )}
          </div>
        </div>
      </div>

      <div className="eval-form-actions">
        <div className="eval-form-actions__hint">
          {allRated ? (
            <span className="text-success-foreground text-[length:var(--text-sm)]">All criteria rated — ready to submit.</span>
          ) : (
            <span className="text-muted-foreground text-[length:var(--text-sm)]">
              {totalCriteriaCount - ratedCount} criteria left to rate before submitting.
            </span>
          )}
          <SaveNote
            state={autosave.isPending ? 'saving' : autosave.isError && unsaved && !readOnly ? (gaveUp ? 'refused' : 'failed') : unsaved ? 'unsaved' : 'saved'}
            savedAt={savedAt}
          />
        </div>
        <div className="eval-form-actions__buttons">
          <Button write
            variant="outline"
            disabled={mutation.isPending}
            onClick={() => save(false)}
          >
            Save draft
          </Button>
          <Button write
            disabled={mutation.isPending}
            onClick={onSubmitClick}
          >
            Submit evaluation
          </Button>
        </div>
      </div>

      <ConfirmModal
        show={confirmSubmit}
        title="Submit evaluation?"
        confirmLabel="Yes, submit"
        confirmVariant="default"
        onConfirm={() => save(true)}
        onCancel={() => setConfirmSubmit(false)}
        pending={mutation.isPending}
      >
        {preview?.score != null && (
          <p className="mb-2">
            Weighted score: <strong>{preview.score.toFixed(1)} out of 100</strong> ({preview.band}).
          </p>
        )}
        Once submitted, your evaluation is locked and cannot be edited. Are you ready to submit?
      </ConfirmModal>
    </SectionCard>
  );
}
