import { Link } from 'react-router-dom';
import { CalendarClock, CalendarX, History } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { StatusBadge, StatusDot } from './StatusBadge';
import EmptyState from './common/EmptyState';
import { skillColorClass } from '../utils/skillColors';
import { initials } from '../utils/initials';
import { externalUrl } from '../utils/externalUrl';
import type { EvaluationSummary, StatusHistoryEntry } from '../types';

interface Props {
  history: StatusHistoryEntry[];
  /** Admin+ only: show a link from an "Interview Completed" entry to its evaluations. */
  canViewEvaluations?: boolean;
  /** The signed-in user. An interviewer pill is a link only for Admin+ or for the interviewer it names: the
   *  interview page answers 404 to everyone else, so a link there is a dead end (#198). */
  currentUserId?: number;
  /** Offer Reschedule / Cancel on a live "Interview Scheduled" entry. Mirrors the page's
   *  canWrite (write role AND the role is still open), so a closed role hides both. */
  canManageInterview?: boolean;
  onReschedule?: (interviewId: number) => void;
  onCancelInterview?: (interviewId: number) => void;
}

const formatDate = (iso: string) =>
  new Date(iso).toLocaleString(undefined, {
    dateStyle: 'medium',
    timeStyle: 'short',
  });

const formatDay = (iso: string) =>
  new Date(iso).toLocaleDateString(undefined, { day: '2-digit', month: 'short', year: 'numeric' });

/** Older "Interview Completed" comments baked the summary in as text; hide that block —
 *  it now renders as structured cards from evaluationSummaries. */
const cleanComment = (comment: string) => comment.split('— Interview evaluations —')[0].trim();

/** Recommendation → status tone class (reuses the shared status-badge palette). */
const recTone = (rec: string | null): string => {
  switch (rec) {
    case 'Recommended': return 'status--success';
    case 'Hold': return 'status--intake';
    case 'Reject': return 'status--reject';
    default: return 'status--muted';
  }
};

const OverallDots = ({ rating }: { rating: number | null }) => (
  <span className="rating-dots" title={rating != null ? `Overall ${rating} of 5` : 'No overall rating'}>
    {[1, 2, 3, 4, 5].map((n) => (
      <span key={n} className={`rating-dot${rating != null && n <= rating ? ' rating-dot--filled' : ''}`} />
    ))}
    <span className="ml-1 text-[length:var(--text-sm)] font-semibold">{rating != null ? `${rating}/5` : '—'}</span>
  </span>
);

/** Rich per-interviewer evaluation summary cards for an "Interview Completed" entry. */
function EvaluationSummaries({ items }: { items: EvaluationSummary[] }) {
  return (
    <div className="eval-summary mt-2">
      <div className="eval-summary__head">
        <svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden="true">
          <path d="M9 12l2 2 4-5M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18z" />
        </svg>
        Interview evaluations
        <span className="eval-summary__count">{items.length}</span>
      </div>
      <div className="eval-summary__grid">
        {items.map((e, idx) => (
          <div key={`${e.interviewerName}-${idx}`} className="eval-card">
            <span className="eval-card__avatar">{initials(e.interviewerName) || '?'}</span>
            <div className="eval-card__body">
              <div className="eval-card__top">
                <span className="eval-card__name">{e.interviewerName}</span>
                <span className={`status-badge ${recTone(e.recommendation)}`}>
                  {e.recommendation === 'Other'
                    ? e.recommendationOther?.trim() || 'Other'
                    : e.recommendation ?? 'No recommendation'}
                </span>
              </div>
              <div className="eval-card__meta">
                <OverallDots rating={e.overallRating} />
                {e.submittedAt && (
                  <span className="text-muted-foreground text-[length:var(--text-sm)]">· {formatDay(e.submittedAt)}</span>
                )}
              </div>
            </div>
          </div>
        ))}
      </div>
    </div>
  );
}

export default function StatusTimeline({
  history,
  canViewEvaluations = false,
  currentUserId,
  canManageInterview = false,
  onReschedule,
  onCancelInterview,
}: Props) {
  if (history.length === 0) {
    return (
      <EmptyState
        icon={<History size={20} strokeWidth={1.75} aria-hidden="true" />}
        title="No status history yet"
        description="Every status change is recorded here, with who made it and when."
      />
    );
  }

  return (
    <ul className="timeline">
      {history.map((entry, i) => {
        const isLatest = i === 0;
        const isLast = i === history.length - 1;
        return (
          <li key={entry.id} className="timeline__item">
            {/* node + connector rail */}
            <div className="timeline__rail">
              <StatusDot status={entry.status} />
              {!isLast && <span className="timeline__line" />}
            </div>

            <div className={`timeline__body${isLast ? ' timeline__body--last' : ''}`}>
              <div className="flex items-center gap-2 flex-wrap">
                <StatusBadge status={entry.status} />
                {isLatest && <span className="timeline__current">Current</span>}
              </div>
              <div className="timeline__meta">
                {formatDate(entry.changedAt)} · {entry.changedBy}
              </div>
              {entry.comment && cleanComment(entry.comment) && (
                <div className="mt-1" style={{ whiteSpace: 'pre-line' }}>{cleanComment(entry.comment)}</div>
              )}
              {entry.evaluationSummaries.length > 0 && (
                <EvaluationSummaries items={entry.evaluationSummaries} />
              )}
              {canViewEvaluations &&
                entry.status === 'Interview Completed' &&
                entry.interviewId && (
                  <div className="mt-1 text-[length:var(--text-sm)]">
                    <Link to={`/interviews/${entry.interviewId}`}>View full evaluations →</Link>
                  </div>
                )}
              {entry.taskDetails && (
                <div className="mt-1 text-[length:var(--text-sm)]">
                  <span className="font-semibold">Task:</span> {entry.taskDetails}
                </div>
              )}
              {externalUrl(entry.submissionUrl) && (
                <div className="mt-1 text-[length:var(--text-sm)]">
                  <span className="font-semibold">Submission:</span>{' '}
                  <a href={externalUrl(entry.submissionUrl)} target="_blank" rel="noreferrer">
                    {entry.submissionUrl}
                  </a>
                </div>
              )}
              {entry.interviewAt && (() => {
                // interviewAt is what was first booked; interviewScheduledAt is where the booking
                // stands now. Reading the latter is what stops a moved interview showing the old
                // date here.
                const cancelled = entry.interviewStatus === 'Cancelled';
                const current = entry.interviewScheduledAt ?? entry.interviewAt;
                const moves = (entry.interviewEvents ?? []).filter(
                  (e) => e.eventType === 'Rescheduled' || e.eventType === 'RescheduledBackdated',
                );
                const pastBooking = (entry.interviewEvents ?? []).find((e) => e.eventType === 'Scheduled' && e.reason);
                const lastMove = moves.length > 0 ? moves[moves.length - 1] : null;
                const cancellation = (entry.interviewEvents ?? []).find((e) => e.eventType === 'Cancelled');
                return (
                  <>
                    <div className="mt-1 text-[length:var(--text-sm)]">
                      <span className="font-semibold">Interview:</span>{' '}
                      <span className={cancelled ? 'line-through text-muted-foreground' : undefined}>
                        {formatDate(current)}
                      </span>
                      {cancelled && <span className="ml-2 status status--reject">Cancelled</span>}
                    </div>
                    {lastMove?.previousScheduledAt && !cancelled && (
                      <div className="text-[length:var(--text-sm)] text-muted-foreground">
                        {lastMove.eventType === 'RescheduledBackdated' && (
                          <span className="status status--interview mr-2">Back-dated</span>
                        )}
                        {lastMove.eventType === 'RescheduledBackdated' ? 'Moved to a past time from' : 'Rescheduled from'}{' '}
                        {formatDate(lastMove.previousScheduledAt)} by {lastMove.actorName}
                        {lastMove.reason ? ` - ${lastMove.reason}` : ''}
                      </div>
                    )}
                    {pastBooking && !lastMove && !cancelled && (
                      <div className="text-[length:var(--text-sm)] text-muted-foreground">
                        Booked for a past time by {pastBooking.actorName} - {pastBooking.reason}
                      </div>
                    )}
                    {cancelled && cancellation?.reason && (
                      <div className="text-[length:var(--text-sm)] text-muted-foreground">
                        Reason: {cancellation.reason}
                      </div>
                    )}
                    {canManageInterview && entry.interviewId && entry.interviewStatus === 'Scheduled' && (
                      <div className="mt-2 flex flex-wrap gap-2">
                        <Button write
                          type="button"
                          size="sm"
                          variant="outline"
                          onClick={() => onReschedule?.(entry.interviewId!)}
                        >
                          <CalendarClock size={14} aria-hidden="true" /> Reschedule
                        </Button>
                        <Button write
                          type="button"
                          size="sm"
                          variant="ghost"
                          onClick={() => onCancelInterview?.(entry.interviewId!)}
                        >
                          <CalendarX size={14} aria-hidden="true" /> Cancel interview
                        </Button>
                      </div>
                    )}
                  </>
                );
              })()}
              {entry.interviewTags.length > 0 && (
                <div className="mt-2 flex flex-wrap gap-1">
                  {entry.interviewTags.map((tag) => (
                    <span key={tag} className={skillColorClass(tag)}>{tag}</span>
                  ))}
                </div>
              )}
              {entry.interviewers.length > 0 && (
                <div className="mt-2">
                  <div className="text-muted-foreground text-[length:var(--text-sm)] mb-1">Interviewers</div>
                  <div className="flex flex-wrap gap-2">
                    {entry.interviewers.map((iv) => {
                      const pill = (
                        <span className="interviewer-pill">
                          <span className="interviewer-pill__avatar">{initials(iv.name) || '?'}</span>
                          {iv.name}
                        </span>
                      );
                      const canOpen = canViewEvaluations || (currentUserId !== undefined && iv.userId === currentUserId);
                      return entry.interviewId && canOpen ? (
                        <Link key={iv.userId} to={`/interviews/${entry.interviewId}`} className="no-underline">
                          {pill}
                        </Link>
                      ) : (
                        <span key={iv.userId}>{pill}</span>
                      );
                    })}
                  </div>
                </div>
              )}
            </div>
          </li>
        );
      })}
    </ul>
  );
}
