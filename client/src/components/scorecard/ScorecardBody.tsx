import type { ReactNode } from 'react';
import { ArrowRight, Check, CircleAlert, Flag, Minus, TriangleAlert, X } from 'lucide-react';

import type { Scorecard, ScorecardDomain, ScorecardScore } from '../../types';
import { RECOMMENDATIONS } from '../../utils/evaluationCriteria';
import { useMediaQuery } from '../../hooks/useMediaQuery';
import { EvaluationReadOnly, type RubricLike } from '../EvaluationForm';
import SectionCard from '../common/SectionCard';
import ScorecardRadar from './ScorecardRadar';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Badge, type BadgeVariant } from '@/components/ui/badge';

const MAX_RATING = 5;
/** Where a rating sits on the 0 to 5 track. The fill and the hiring-bar marker both use it, so they cannot drift apart. */
const pct = (rating: number) => `${(rating / MAX_RATING) * 100}%`;

const STATUS: Record<NonNullable<ScorecardDomain['status']>, { label: string; variant: BadgeVariant; icon: ReactNode }> = {
  Strong: { label: 'Strong', variant: 'success', icon: <Check aria-hidden="true" /> },
  MeetsBar: { label: 'Meets bar', variant: 'neutral', icon: <Check aria-hidden="true" /> },
  BelowBar: { label: 'Below bar', variant: 'warning', icon: <TriangleAlert aria-hidden="true" /> },
};

/** Bands are data, so their colour comes from where they stand in the list, best first, and not from their names. */
function bandVariant(result: ScorecardScore): BadgeVariant {
  const ordered = [...result.bands].sort((a, b) => b.minScore - a.minScore);
  const position = ordered.findIndex((b) => b.label === result.band) / Math.max(1, ordered.length - 1);
  return position < 0.4 ? 'success' : position < 1 ? 'warning' : 'danger';
}

const lines = (text?: string | null) => (text ?? '').split('\n').map((l) => l.trim()).filter(Boolean);

function Points({ title, icon, points, empty }: { title: string; icon: ReactNode; points: string[]; empty?: string }) {
  if (points.length === 0 && !empty) return null;
  return (
    <SectionCard title={<span className="flex items-center gap-2 [&_svg]:size-4">{icon}{title}</span>}>
      {points.length === 0 ? (
        <p className="text-muted-foreground">{empty}</p>
      ) : (
        <ul className="flex list-disc flex-col gap-1 pl-5">
          {points.map((p, i) => <li key={i} className="break-words">{p}</li>)}
        </ul>
      )}
    </SectionCard>
  );
}

function DomainRow({ domain, index, hiringBar }: { domain: ScorecardDomain; index: number; hiringBar: number }) {
  // The one-line layout starts at lg: at md the sidebar leaves the bar no room.
  const status = domain.status ? STATUS[domain.status] : null;
  return (
    <li className="grid grid-cols-[1fr_auto] items-center gap-x-4 gap-y-2 py-3 lg:grid-cols-[minmax(0,15rem)_minmax(0,1fr)_5rem_7rem]" data-testid="domain-row">
      <div className="min-w-0">
        <p className="break-words font-medium">{index + 1}. {domain.name}</p>
        <p className="text-[length:var(--text-sm)] text-muted-foreground">
          Weight {domain.weight} · {domain.ratedCount} of {domain.criteriaCount} rated
        </p>
      </div>
      {/* The bar repeats the average beside it, so it is decoration to a screen reader. */}
      <div aria-hidden="true" className="relative order-last col-span-2 h-3 rounded-full bg-muted [print-color-adjust:exact] lg:order-none lg:col-span-1" data-testid="domain-track">
        {domain.average != null && (
          <div className="h-full rounded-full bg-primary [print-color-adjust:exact]" style={{ width: pct(domain.average) }} data-testid="domain-fill" />
        )}
        <div className="absolute -inset-y-1 w-0 border-l-2 border-dashed border-foreground/60" style={{ left: pct(hiringBar) }} data-testid="hiring-bar" />
      </div>
      <div className="text-right lg:order-none">
        <p className="font-semibold tabular-nums">{domain.average != null ? domain.average.toFixed(2) : 'Not rated'}</p>
        {domain.contribution != null && (
          <p className="text-[length:var(--text-sm)] tabular-nums text-muted-foreground">
            {domain.contribution.toFixed(1)}/{domain.weight}<span className="sr-only"> points</span>
          </p>
        )}
      </div>
      <div className="col-start-2 justify-self-end lg:col-start-auto lg:justify-self-start">
        {status && <Badge variant={status.variant} className="before:hidden">{status.icon}{status.label}</Badge>}
      </div>
    </li>
  );
}

/**
 * One interviewer's scorecard, without page chrome (#165). Every number comes from the server, which computes it from the
 * rubric as it was at submit.
 *
 * `rubric` is only for an evaluation from before weighted scoring, to label the ratings it shows instead of a score.
 */
export default function ScorecardBody({ card, rubric }: { card: Scorecard; rubric?: RubricLike | null }) {
  const { evaluation, result } = card;
  // Not hidden with CSS: recharts measures zero inside display:none, and eight two-line labels do not fit a phone.
  const wide = useMediaQuery('(min-width: 768px)');

  if (!result) {
    return (
      <div className="flex min-w-0 flex-col gap-[var(--stack-gap)]">
        <Alert variant="info">
          <AlertDescription>This evaluation predates weighted scoring. Showing the ratings as submitted.</AlertDescription>
        </Alert>
        <SectionCard title={evaluation.interviewerName}>
          <EvaluationReadOnly evaluation={evaluation} rubric={rubric} />
        </SectionCard>
      </div>
    );
  }

  const gates = result.domains.filter((d) => d.gateMinAverage != null);
  const failed = gates.filter((d) => d.gatePassed === false);
  const recommendation = RECOMMENDATIONS.find((r) => r.value === evaluation.recommendation)?.label ?? evaluation.recommendation;
  const showRadar = wide && result.domains.filter((d) => d.average != null).length >= 3;
  const bands = [...result.bands].sort((a, b) => b.minScore - a.minScore);

  return (
    <div className="flex min-w-0 flex-col gap-[var(--stack-gap)]">
      <div className="grid gap-[var(--stack-gap)] sm:grid-cols-2">
        <SectionCard title="Overall interview score">
          <p className="metric-value" data-testid="overall-score">
            {result.score != null ? result.score.toFixed(1) : 'No score'}
            {result.score != null && <small> / 100</small>}
          </p>
          {result.assessedWeight < result.totalWeight && (
            <p className="text-[length:var(--text-sm)] text-muted-foreground">
              Based on {result.assessedWeight} of {result.totalWeight} weight points. The rest was not rated and is left out.
            </p>
          )}
        </SectionCard>
        <SectionCard title="Recommendation">
          <div className="flex flex-col items-start gap-2">
            {result.band && <Badge variant={bandVariant(result)} data-testid="band">{result.band}</Badge>}
            {result.bandBeforeGates && (
              <p className="text-[length:var(--text-sm)]">
                The score alone would be {result.bandBeforeGates}. It is lowered because {failed.map((d) => d.gateLabel ?? d.name).join(' and ')} did not
                pass.
              </p>
            )}
            <p className="text-[length:var(--text-sm)] text-muted-foreground">
              Interviewer: {recommendation ?? 'none given'}
              {evaluation.recommendation === 'Other' && evaluation.recommendationOther ? ` (${evaluation.recommendationOther})` : ''}
              {evaluation.overallRating != null && `, overall rating ${evaluation.overallRating} of 5`}
            </p>
          </div>
        </SectionCard>
      </div>

      <div className={showRadar ? 'grid gap-[var(--stack-gap)] lg:grid-cols-2' : 'grid gap-[var(--stack-gap)]'}>
        {showRadar && (
          <SectionCard title="Domain profile" description={`Average out of 5. The dashed line is the hiring bar, ${result.hiringBar.toFixed(1)}.`}>
            <ScorecardRadar domains={result.domains} hiringBar={result.hiringBar} />
            <p className="sr-only">A chart of the domain averages. The same numbers are in the list under Domain scores.</p>
          </SectionCard>
        )}
        <SectionCard title="Summary">
          <p className="whitespace-pre-wrap break-words">{evaluation.generalAssessment || <span className="text-muted-foreground">No summary was written.</span>}</p>
          {gates.length > 0 && (
            <>
              <h4 className="mt-6 mb-3 font-semibold">Gate checks</h4>
              <ul className="grid gap-3 grid-cols-[repeat(auto-fill,minmax(min(16rem,100%),1fr))]">
                {gates.map((d) => (
                  <li key={d.name} className="flex items-start gap-2">
                    {d.gatePassed == null ? (
                      <Badge variant="neutral" className="before:hidden"><Minus aria-hidden="true" />Not rated</Badge>
                    ) : d.gatePassed ? (
                      <Badge variant="success" className="before:hidden"><Check aria-hidden="true" />Pass</Badge>
                    ) : (
                      <Badge variant="danger" className="before:hidden"><X aria-hidden="true" />Fail</Badge>
                    )}
                    <span className="min-w-0">
                      <span className="block break-words font-medium">{d.gateLabel ?? d.name}</span>
                      <span className="block text-[length:var(--text-sm)] text-muted-foreground">
                        {d.gateLabel ? `${d.name}: average` : 'Average'} at least {d.gateMinAverage!.toFixed(1)}
                      </span>
                    </span>
                  </li>
                ))}
              </ul>
            </>
          )}
        </SectionCard>
      </div>

      <SectionCard title="Domain scores" description={`The bar is the average from 0 to 5, the dashed line the hiring bar (${result.hiringBar.toFixed(1)}), and the points the weighted contribution.`}>
        <ol className="flex flex-col divide-y divide-border">
          {result.domains.map((d, i) => <DomainRow key={d.name} domain={d} index={i} hiringBar={result.hiringBar} />)}
        </ol>
      </SectionCard>

      <div className="grid gap-[var(--stack-gap)] md:grid-cols-2">
        <Points title="Strengths" icon={<Check aria-hidden="true" />} points={lines(evaluation.strengths)} />
        <Points title="Concerns" icon={<CircleAlert aria-hidden="true" />} points={lines(evaluation.concerns)} />
        <Points title="Red flags" icon={<Flag aria-hidden="true" />} points={lines(evaluation.redFlags)} empty="None observed" />
        <Points title="Next steps" icon={<ArrowRight aria-hidden="true" />} points={lines(evaluation.nextSteps)} />
      </div>

      <p className="text-[length:var(--text-sm)] text-muted-foreground">
        Score: each domain&apos;s average divided by 5, times its weight, over the domains that were rated.{' '}
        {bands.map((b) => `${b.label} from ${b.minScore}`).join(', ')}.
        {gates.length > 0 && bands.some((b) => b.isGateFailureCap) && ` A failed gate limits the result to ${bands.find((b) => b.isGateFailureCap)!.label}.`}
        {card.rubricName && ` Rubric: ${card.rubricName}, as it was when submitted.`}
      </p>
    </div>
  );
}
