import { Link, useLocation, useParams, useSearchParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { isAxiosError } from 'axios';
import { ChevronLeft, Printer } from 'lucide-react';

import { useAuth } from '../auth/AuthContext';
import { getInterviewEvaluationRubric, getScorecards } from '../services/api';
import EmptyState from '../components/common/EmptyState';
import LoadingPanel from '../components/common/Loading';
import Page from '../components/common/Page';
import PageHeader from '../components/common/PageHeader';
import ScorecardBody from '../components/scorecard/ScorecardBody';
import { Button } from '@/components/ui/button';
import { NativeSelect } from '@/components/ui/native-select';
import { queryKeys } from '@/queryKeys';

/** An interview's scorecards, one interviewer at a time (#165). `?by=<user id>` picks one, so each can be linked to. */
export default function ScorecardPage() {
  const interviewId = Number(useParams().id);
  const [params, setParams] = useSearchParams();
  const from = (useLocation().state as { from?: string } | null)?.from;
  const { canWriteCandidates } = useAuth();

  const { data: cards, isLoading, error } = useQuery({
    queryKey: queryKeys.interviews.scorecards(interviewId),
    queryFn: () => getScorecards(interviewId),
    retry: false,
  });
  const card = cards?.find((c) => String(c.evaluation.interviewerUserId) === params.get('by')) ?? cards?.[0];

  const { data: rubric } = useQuery({
    queryKey: queryKeys.interviews.rubric(interviewId),
    queryFn: () => getInterviewEvaluationRubric(interviewId),
    enabled: !!card?.isLegacy,
    retry: false,
  });

  if (isLoading) return <LoadingPanel label="Loading scorecard…" />;

  if (!card) {
    const none = !error || (isAxiosError(error) && error.response?.status === 404);
    return (
      <EmptyState
        page
        variant={none ? 'empty' : 'error'}
        title={none ? 'No scorecard to show' : 'Failed to load the scorecard'}
        description={
          none
            ? 'A scorecard appears once an evaluation is submitted, for the people who may read it.'
            : 'The request failed. Refresh the page to try again.'
        }
        action={<Button asChild variant="outline"><Link to="/">Back to dashboard</Link></Button>}
      />
    );
  }

  // Whoever linked here says where "back" is. Otherwise the report for those who can open it, else the interview.
  const back = from ?? (canWriteCandidates ? `/candidates/${card.candidateId}/evaluations` : `/interviews/${interviewId}`);

  return (
    <Page className="evaluation-report">
      <Link to={back} className="back-link print:hidden">
        <ChevronLeft size={14} strokeWidth={1.75} aria-hidden="true" />
        Back
      </Link>
      <PageHeader
        title={card.candidateName}
        description={[
          card.roleApplied,
          'interview scorecard',
          new Date(card.scheduledAt).toLocaleDateString(undefined, { dateStyle: 'medium' }),
          `by ${card.evaluation.interviewerName}`,
        ].filter(Boolean).join(' · ')}
        actions={
          <>
            {cards!.length > 1 && (
              <NativeSelect
                className="print:hidden"
                wrapperClassName="print:hidden"
                aria-label="Interviewer"
                value={card.evaluation.interviewerUserId}
                onChange={(e) => setParams({ by: e.target.value }, { replace: true, state: { from } })}
              >
                {cards!.map((c) => (
                  <option key={c.evaluation.interviewerUserId} value={c.evaluation.interviewerUserId}>{c.evaluation.interviewerName}</option>
                ))}
              </NativeSelect>
            )}
            <Button variant="outline" className="print:hidden" onClick={() => window.print()}>
              <Printer size={14} strokeWidth={1.75} aria-hidden="true" />
              Print
            </Button>
          </>
        }
      />
      <ScorecardBody card={card} rubric={rubric} />
    </Page>
  );
}
