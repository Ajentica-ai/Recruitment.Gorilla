import { FIELD_LIMITS } from '@/utils/candidateFieldLimits';
import { serverErrorMessage } from '@/lib/evaluationShares';
import { useEffect, useState } from 'react';
import { isAxiosError } from 'axios';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import ShareEarlierRoundsField from './ShareEarlierRoundsField';
import { SearchableMultiSelect } from './SearchableSelect';
import { useToast } from './ToastStack';
import { CheckboxField } from '@/components/ui/field';
import { Label } from '@/components/ui/label';
import { Input } from '@/components/ui/input';
import { DatePicker } from '@/components/ui/date-picker';
import { Textarea } from '@/components/ui/textarea';
import { Button } from '@/components/ui/button';
import { Spinner } from '@/components/ui/spinner';
import { NativeSelect } from '@/components/ui/native-select';
import {
  Sheet,
  SheetBody,
  SheetContent,
  SheetFooter,
  SheetHeader,
  SheetTitle,
} from '@/components/ui/sheet';
import {
  addStatus,
  getActiveInterviewTypes,
  getAssignableUsers,
  getCandidateEmailOptions,
  getNextStatusOptions,
} from '../services/api';
import { DURATION_OPTIONS } from '@/lib/interviewOptions';
import { FUTURE_ONLY_ERROR, PAST_REASON_ERROR, PAST_TIME_NOTE, isPastTime } from '@/lib/backdating';
import { useOptionalAuth } from '../auth/AuthContext';
import { queryKeys } from '@/queryKeys';

const Req = () => (
  <span className="text-[var(--danger-text)]" aria-hidden="true">
    *
  </span>
);

interface AddStatusFieldErrors {
  status?: string;
  comment?: string;
  taskDetails?: string;
  submissionUrl?: string;
  interviewAt?: string;
  interviewers?: string;
}

export interface AddStatusModalProps {
  candidateId: number;
  candidateName?: string;
  initialStatus?: string;
  show: boolean;
  onHide: () => void;
  onAdded: () => void;
}

export default function AddStatusModal({
  candidateId,
  candidateName,
  initialStatus,
  show,
  onHide,
  onAdded,
}: AddStatusModalProps) {
  const { addToast } = useToast();
  // A Recruiter or Super Admin may book an interview for a time that has passed (#263); anyone else may not.
  const auth = useOptionalAuth();
  const canBackdate = auth?.hasAnyRole('SuperAdmin', 'Recruiter') ?? false;
  const [status, setStatus] = useState(initialStatus || '');
  const [comment, setComment] = useState('');
  const [taskDetails, setTaskDetails] = useState('');
  const [submissionUrl, setSubmissionUrl] = useState('');
  const [interviewAt, setInterviewAt] = useState('');
  const [durationMinutes, setDurationMinutes] = useState(60);
  const [interviewerIds, setInterviewerIds] = useState<number[]>([]);
  const [interviewTypeIds, setInterviewTypeIds] = useState<number[]>([]);
  const [shareEarlierRounds, setShareEarlierRounds] = useState(false);
  // What the recruiter chose for the status on screen; null means the admin's default for its template applies (#15).
  const [emailChoice, setEmailChoice] = useState<boolean | null>(null);
  const [fieldErrors, setFieldErrors] = useState<AddStatusFieldErrors>({});
  const queryClient = useQueryClient();

  const { data: statusOptions = [] } = useQuery({
    queryKey: queryKeys.options.nextStatuses(candidateId),
    queryFn: () => getNextStatusOptions(candidateId),
    enabled: show && !!candidateId,
  });

  useEffect(() => {
    if (initialStatus) {
      setStatus(initialStatus);
    }
  }, [initialStatus, show]);

  const requiresComment =
    status === 'Technical Assessment' ||
    status === 'Interview Completed' ||
    status === 'Reject' ||
    status === 'Discontinued';
  const requiresTaskDetails = status === 'Technical Assessment';
  const requiresSubmissionUrl = status === 'Submission Received' || status === 'Submission Receieved';
  const requiresInterviewAt = status === 'Interview Scheduled';
  const requiresInterviewers = status === 'Interview Scheduled';
  const backdating = requiresInterviewAt && canBackdate && isPastTime(interviewAt);

  const { data: emailOptions = [] } = useQuery({
    queryKey: queryKeys.candidates.emailOptions,
    queryFn: getCandidateEmailOptions,
    enabled: show,
  });
  const emailTemplate =
    emailOptions.find((o) => o.statuses.includes(status)) ?? emailOptions.find((o) => o.key === 'StatusUpdate');
  // Nobody is invited to an interview that has already happened, so the box is not offered for one.
  const offersEmail = !!status && !!emailTemplate && !(requiresInterviewAt && isPastTime(interviewAt));
  const emailCandidate = offersEmail && (emailChoice ?? emailTemplate.enabled);

  const { data: assignableUsers = [] } = useQuery({
    queryKey: queryKeys.interviews.assignableUsers,
    queryFn: getAssignableUsers,
    enabled: requiresInterviewers && show,
  });

  const { data: interviewTypes = [] } = useQuery({
    queryKey: queryKeys.options.interviewTypes,
    queryFn: getActiveInterviewTypes,
    enabled: requiresInterviewers && show,
  });

  const clearFE = (field: keyof AddStatusFieldErrors) =>
    setFieldErrors((fe) => ({ ...fe, [field]: undefined }));

  const resetForm = () => {
    setStatus(initialStatus || '');
    setComment('');
    setTaskDetails('');
    setSubmissionUrl('');
    setInterviewAt('');
    setDurationMinutes(60);
    setInterviewerIds([]);
    setInterviewTypeIds([]);
    setShareEarlierRounds(false);
    setEmailChoice(null);
    setFieldErrors({});
  };

  const handleHide = () => {
    resetForm();
    onHide();
  };

  const mutation = useMutation({
    mutationFn: () =>
      addStatus(candidateId, {
        status: status.trim(),
        comment: comment.trim() || null,
        taskDetails: taskDetails.trim() || null,
        submissionUrl: submissionUrl.trim() || null,
        interviewAt: interviewAt ? new Date(interviewAt).toISOString() : null,
        interviewerUserIds: requiresInterviewers ? interviewerIds : null,
        interviewTypeOptionIds: requiresInterviewers ? interviewTypeIds : null,
        interviewDurationMinutes: requiresInterviewAt ? durationMinutes : null,
        shareEarlierRoundsWithPanel: requiresInterviewers ? shareEarlierRounds : false,
        emailCandidate,
      }),
    onSuccess: () => {
      resetForm();
      void queryClient.invalidateQueries({ queryKey: queryKeys.candidates.all });
      void queryClient.invalidateQueries({ queryKey: queryKeys.candidates.detail(candidateId) });
      void queryClient.invalidateQueries({ queryKey: queryKeys.options.nextStatuses(candidateId) });
      void queryClient.invalidateQueries({ queryKey: queryKeys.notifications });
      void queryClient.invalidateQueries({ queryKey: queryKeys.interviews.mine });
      void queryClient.invalidateQueries({ queryKey: queryKeys.candidates.emails(candidateId) });
      // The dashboard's KPI tiles (e.g. Recommended) are keyed off CurrentStatus too, and were
      // going stale after a status change since nothing told them to refetch.
      void queryClient.invalidateQueries({ queryKey: queryKeys.dashboard.all });
      addToast(`Status updated to '${status}'.`);
      onAdded();
    },
    onError: (err) => {
      addToast(serverErrorMessage(err, 'Failed to add status.'), 'danger');
      // Someone else moved the candidate first (#276): show where they are now and what can follow.
      if (isAxiosError(err) && err.response?.status === 409) {
        void queryClient.invalidateQueries({ queryKey: queryKeys.candidates.all });
        void queryClient.invalidateQueries({ queryKey: queryKeys.candidates.detail(candidateId) });
        void queryClient.invalidateQueries({ queryKey: queryKeys.options.nextStatuses(candidateId) });
      }
    },
  });

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const errs: AddStatusFieldErrors = {};
    if (!status) errs.status = 'Status is required.';
    if (requiresComment && !comment.trim()) errs.comment = 'A comment is required.';
    if (requiresTaskDetails && !taskDetails.trim()) errs.taskDetails = 'Task details are required.';
    if (requiresSubmissionUrl && !submissionUrl.trim()) errs.submissionUrl = 'Submission link is required.';
    if (requiresInterviewAt && !interviewAt) errs.interviewAt = 'Interview date/time is required.';
    else if (requiresInterviewAt && isPastTime(interviewAt)) {
      // The comment doubles as the reason for a time that has passed.
      if (!canBackdate) errs.interviewAt = FUTURE_ONLY_ERROR;
      else if (!comment.trim()) errs.comment = PAST_REASON_ERROR;
    }
    if (requiresInterviewers && interviewerIds.length === 0)
      errs.interviewers = 'Select at least one interviewer.';
    if (Object.keys(errs).length > 0) {
      setFieldErrors(errs);
      return;
    }
    mutation.mutate();
  };

  return (
    <Sheet open={show} onOpenChange={(open) => { if (!open) { (handleHide)(); } }}>
<SheetContent className="sm:w-[min(42rem,100vw)]">
      <form onSubmit={handleSubmit} noValidate className="contents">
        <SheetHeader>
          <SheetTitle>
            {candidateName ? `Advance Status — ${candidateName}` : 'Add a status'}
          </SheetTitle>
        </SheetHeader>
        <SheetBody>
          <p className="form-help mb-6">
            Moves the candidate to the next stage and records who changed it.
          </p>
          {statusOptions.length === 0 && !initialStatus && (
            <div className="alert-info-soft mb-6">
              No next status is available from the candidate&apos;s current status.
            </div>
          )}
          <div className="grid grid-cols-12 gap-6">
            <div className="col-span-12 md:col-span-12">
              <Label className="mb-1">
                New status <Req />
              </Label>
              <NativeSelect
                value={status}
                onChange={(e) => {
                  setStatus(e.target.value);
                  setEmailChoice(null); // the choice was about the other status's email
                  clearFE('status');
                }}
                aria-invalid={!!fieldErrors.status || undefined}
              >
                <option value="">Select status</option>
                {statusOptions.map((option) => (
                  <option key={option.id} value={option.name}>
                    {option.name}
                  </option>
                ))}
                {initialStatus && !statusOptions.some((o) => o.name === initialStatus) && (
                  <option value={initialStatus}>{initialStatus}</option>
                )}
              </NativeSelect>
              {fieldErrors.status ? <p className="text-[length:var(--text-sm)] text-[var(--danger-text)]">{fieldErrors.status}</p> : null}
            </div>

            {requiresTaskDetails && (
              <div className="col-span-12 md:col-span-12">
                <Label className="mb-1">
                  Task details <Req />
                </Label>
                <Textarea
                  rows={2}
                  maxLength={FIELD_LIMITS.statusText}
                  value={taskDetails}
                  onChange={(e) => {
                    setTaskDetails(e.target.value);
                    clearFE('taskDetails');
                  }}
                  aria-invalid={!!fieldErrors.taskDetails || undefined}
                />
                {fieldErrors.taskDetails ? <p className="text-[length:var(--text-sm)] text-[var(--danger-text)]">{fieldErrors.taskDetails}</p> : null}
              </div>
            )}

            {requiresSubmissionUrl && (
              <div className="col-span-12 md:col-span-12">
                <Label className="mb-1">
                  Submission link <Req />
                </Label>
                <Input
                  type="url"
                  maxLength={FIELD_LIMITS.statusText}
                  value={submissionUrl}
                  onChange={(e) => {
                    setSubmissionUrl(e.target.value);
                    clearFE('submissionUrl');
                  }}
                  aria-invalid={!!fieldErrors.submissionUrl || undefined}
                />
                {fieldErrors.submissionUrl ? <p className="text-[length:var(--text-sm)] text-[var(--danger-text)]">{fieldErrors.submissionUrl}</p> : null}
              </div>
            )}

            {requiresInterviewAt && (
              <div className="col-span-12 md:col-span-12">
                <Label className="mb-1">
                  Interview date/time <Req />
                </Label>
                <DatePicker
                  withTime
                  value={interviewAt}
                  onChange={(v) => {
                    setInterviewAt(v);
                    clearFE('interviewAt');
                  }}
                  aria-invalid={!!fieldErrors.interviewAt || undefined}
                />
                {backdating ? <p className="form-help mt-1">{PAST_TIME_NOTE}</p> : null}
                {fieldErrors.interviewAt ? <p className="text-[length:var(--text-sm)] text-[var(--danger-text)]">{fieldErrors.interviewAt}</p> : null}
              </div>
            )}

            {requiresInterviewAt && (
              <div className="col-span-12 md:col-span-12">
                <Label className="mb-1">Duration</Label>
                <NativeSelect
                  value={durationMinutes}
                  onChange={(e) => setDurationMinutes(Number(e.target.value))}
                  aria-label="Interview duration"
                >
                  {DURATION_OPTIONS.map((m) => (
                    <option key={m} value={m}>
                      {m} minutes
                    </option>
                  ))}
                </NativeSelect>
                <p className="text-[length:var(--text-sm)] leading-[var(--leading-normal)] text-muted-foreground">Sets the end time on the calendar invite sent to interviewers.</p>
              </div>
            )}

            {requiresInterviewers && (
              <div className="col-span-12 md:col-span-12">
                <Label className="mb-1">Interview types</Label>
                <SearchableMultiSelect
                  options={interviewTypes.map((t) => ({ id: t.id, name: t.name }))}
                  value={interviewTypeIds}
                  onChange={setInterviewTypeIds}
                  placeholder="Tag this interview (Technical, HR, 1st Level…)"
                  itemNoun="interview types"
                />
                <p className="text-[length:var(--text-sm)] leading-[var(--leading-normal)] text-muted-foreground">Optional tags shown on the status history and interview page.</p>
              </div>
            )}

            {requiresInterviewers && (
              <div className="col-span-12 md:col-span-12">
                <Label className="mb-1">
                  Interviewers <Req />
                </Label>
                <SearchableMultiSelect
                  options={assignableUsers.map((u) => ({ id: u.id, name: u.name }))}
                  value={interviewerIds}
                  onChange={(ids) => {
                    setInterviewerIds(ids);
                    clearFE('interviewers');
                  }}
                  placeholder="Search users to assign…"
                  itemNoun="interviewers"
                />
                {fieldErrors.interviewers && (
                  <div className="text-[var(--danger-text)] text-[length:var(--text-sm)] mt-1">{fieldErrors.interviewers}</div>
                )}
                <p className="text-[length:var(--text-sm)] leading-[var(--leading-normal)] text-muted-foreground">Assigned users are notified and can fill the evaluation form.</p>
              </div>
            )}

            {requiresInterviewers && (
              <ShareEarlierRoundsField
                candidateId={candidateId}
                enabled={show}
                checked={shareEarlierRounds}
                onChange={setShareEarlierRounds}
              />
            )}

            <div className="col-span-12 md:col-span-12">
              {requiresComment || backdating ? (
                <Label className="mb-1">
                  {backdating ? 'Reason' : 'Comment'} <Req />
                </Label>
              ) : (
                requiresInterviewers && <Label className="mb-1">Notes for interviewers (optional)</Label>
              )}
              <Textarea
                rows={2}
                placeholder={
                  backdating
                    ? 'Why is this time in the past?'
                    : requiresComment || requiresInterviewers
                      ? ''
                      : 'Comment (optional)'
                }
                maxLength={backdating ? FIELD_LIMITS.statusText : undefined}
                value={comment}
                onChange={(e) => {
                  setComment(e.target.value);
                  clearFE('comment');
                }}
                aria-invalid={!!fieldErrors.comment || undefined}
              />
              {requiresInterviewers && (
                <p className="text-[length:var(--text-sm)] leading-[var(--leading-normal)] text-muted-foreground">Shared with the assigned interviewers on the interview page.</p>
              )}
              {fieldErrors.comment ? <p className="text-[length:var(--text-sm)] text-[var(--danger-text)]">{fieldErrors.comment}</p> : null}
            </div>

            {offersEmail && (
              <div className="col-span-12 md:col-span-12">
                <CheckboxField
                  id="email-candidate"
                  label="Email the candidate"
                  description={`Sends the "${emailTemplate.name}" email. ${
                    requiresTaskDetails ? 'It includes the task details, not your comment.' : 'Your comment is not included.'
                  }`}
                  checked={emailCandidate}
                  onCheckedChange={(c) => setEmailChoice(c === true)}
                />
              </div>
            )}
          </div>
        </SheetBody>
        <SheetFooter>
          <Button type="button" variant="outline" onClick={handleHide}>
            Cancel
          </Button>
          <Button write type="submit" disabled={mutation.isPending}>
            {mutation.isPending ? (
              <>
                <Spinner aria-hidden="true" /> Saving…
              </>
            ) : (
              'Save status'
            )}
          </Button>
        </SheetFooter>
      </form>
    </SheetContent>
</Sheet>
  );
}
