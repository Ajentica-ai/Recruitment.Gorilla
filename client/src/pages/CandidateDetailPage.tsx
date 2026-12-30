import { useEffect, useRef, useState } from 'react';
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { isAxiosError } from 'axios';
import { ChevronLeft, ClipboardList, FileText, History, Pencil, Plus, Trash2 } from 'lucide-react';
import {
  deleteCandidate,
  getActiveRoleOptions,
  getActiveSkillOptions,
  getActiveSourceOptions,
  getCandidate,
  previewCvFile,
  updateCandidate,
} from '../services/api';
import StatusTimeline from '../components/StatusTimeline';
import ReadOnlyCandidateProfile from '../components/ReadOnlyCandidateProfile';
import CvPreviewDialog, { type CvPreview } from '../components/CvPreviewDialog';
import AddStatusModal from '../components/AddStatusModal';
import RescheduleInterviewModal from '../components/RescheduleInterviewModal';
import CancelInterviewModal from '../components/CancelInterviewModal';
import CandidatePipelineStepper from '../components/CandidatePipelineStepper';
import ReferrerLookupField from '../components/ReferrerLookupField';
import { SearchableSelect, SearchableMultiSelect } from '../components/SearchableSelect';
import { StatusBadge } from '../components/StatusBadge';
import { useToast } from '../components/ToastStack';
import Avatar from '../components/common/Avatar';
import ConfirmModal from '../components/common/ConfirmModal';
import EmptyState from '../components/common/EmptyState';
import Page from '../components/common/Page';
import SectionCard from '../components/common/SectionCard';
import UnsavedChangesGuard from '../components/common/UnsavedChangesGuard';
import LoadingPanel from '../components/common/Loading';
import RowActions, { RowAction, RowActionSeparator } from '../components/common/RowActions';
import EvaluationReportDrawer from '../components/EvaluationReportDrawer';
import ShareEvaluationsControl from '../components/ShareEvaluationsControl';
import CandidateEmailsCard from '../components/CandidateEmailsCard';
import OfferCard from '../components/offers/OfferCard';
import { useAuth } from '../auth/AuthContext';
import type { CandidateDetail, UpdateCandidatePayload } from '../types';
import { Label } from '@/components/ui/label';
import { FIELD_LIMITS } from '@/utils/candidateFieldLimits';
import { serverErrorMessage } from '@/lib/evaluationShares';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import { Button } from '@/components/ui/button';
import { CheckboxField } from '@/components/ui/field';
import { Sheet, SheetBody, SheetContent, SheetHeader, SheetTitle } from '@/components/ui/sheet';
import { queryKeys } from '@/queryKeys';

const EMAIL_REGEX = /^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-z]{2,}$/i;

function Req() {
  return <span className="required-star" aria-hidden="true">*</span>;
}

export default function CandidateDetailPage() {
  const { id } = useParams<{ id: string }>();
  const candidateId = Number(id);
  // The candidates search that led here, marked in the CV viewer (#14).
  const cvSearch = useSearchParams()[0].get('q') ?? '';
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const { user, canWriteCandidates, isAdminOrAbove } = useAuth();
  const { addToast } = useToast();
  const [confirmDelete, setConfirmDelete] = useState(false);
  const [editing, setEditing] = useState(false);
  const [addingStatus, setAddingStatus] = useState(false);
  const [showHistoryDrawer, setShowHistoryDrawer] = useState(false);
  // Which booking the reschedule / cancel dialogs are acting on (null = closed).
  const [reschedulingInterviewId, setReschedulingInterviewId] = useState<number | null>(null);
  const [cancellingInterviewId, setCancellingInterviewId] = useState<number | null>(null);
  /**
   * Whether closing the status drawer should put the history drawer back.
   *
   * "Add status" is reachable from two places: the page header, where no drawer
   * was open and none should appear, and the history drawer's own "Advance
   * Stage", which has to close first because two stacked panels is a poor shape
   * on a phone. Only the second case returns, so the reader keeps their place in
   * the timeline instead of landing back on the page and reopening it.
   */
  const [returnToHistory, setReturnToHistory] = useState(false);

  const closeStatusDrawer = () => {
    setAddingStatus(false);
    if (returnToHistory) {
      setReturnToHistory(false);
      setShowHistoryDrawer(true);
    }
  };
  const [showReportDrawer, setShowReportDrawer] = useState(false);
  const [cvPreview, setCvPreview] = useState<CvPreview | null>(null);
  const [loadingCvId, setLoadingCvId] = useState<number | null>(null);
  const cvUrlRef = useRef<string | null>(null);

  const revokeCvUrl = () => {
    if (cvUrlRef.current) {
      URL.revokeObjectURL(cvUrlRef.current);
      cvUrlRef.current = null;
    }
  };
  useEffect(() => revokeCvUrl, []);

  const openCvPreview = async (fileId: number, fileName: string) => {
    setLoadingCvId(fileId);
    try {
      revokeCvUrl();
      const { url, contentType } = await previewCvFile(candidateId, fileId);
      cvUrlRef.current = url;
      setCvPreview({ url, contentType, fileName, fileId });
    } catch {
      addToast('Could not open the CV. Please try again.', 'danger');
    } finally {
      setLoadingCvId(null);
    }
  };

  const { data, isLoading, error } = useQuery({
    queryKey: queryKeys.candidates.detail(candidateId),
    queryFn: () => getCandidate(candidateId),
    enabled: Number.isFinite(candidateId),
    retry: (failureCount, error) =>
      !(isAxiosError(error) && error.response?.status === 404) && failureCount < 3,
  });

  const deleteMutation = useMutation({
    mutationFn: () => deleteCandidate(candidateId),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.candidates.all });
      navigate('/candidates');
    },
  });

  const updateMutation = useMutation({
    mutationFn: (updates: UpdateCandidatePayload) => updateCandidate(candidateId, updates),
    onSuccess: () => {
      addToast('Candidate details updated successfully.');
      void queryClient.invalidateQueries({ queryKey: queryKeys.candidates.detail(candidateId) });
      void queryClient.invalidateQueries({ queryKey: queryKeys.candidates.all });
    },
    onError: (err) => addToast(serverErrorMessage(err, 'Failed to update candidate. Please check your inputs.'), 'danger'),
  });

  if (isLoading) return <LoadingPanel label="Loading candidate…" />;
  // A failed refresh keeps the page, or an edit under way would be lost with it (#292). Not when the candidate is gone.
  if (!data || (isAxiosError(error) && error.response?.status === 404)) {
    return (
      <EmptyState
        page
        variant="error"
        title="Couldn't load this candidate"
        description="The record may have been deleted, or the request failed."
        action={
          <Button asChild variant="outline">
            <Link to="/candidates">Back to candidates</Link>
          </Button>
        }
      />
    );
  }

  const role = data.roleApplied ?? data.appliedRole;
  const canWrite = canWriteCandidates && !data.roleClosed;

  return (
    <Page tight>
      <div className="flex flex-col gap-1.5">
        {/* Kept as a link with this exact text — e2e/smoke.spec.ts navigates by it. */}
        <Link to="/candidates" className="back-link">
          <ChevronLeft size={14} strokeWidth={1.75} aria-hidden="true" />
          Back to candidates
        </Link>

        {/* The action group used to be six buttons of equal weight — CV File,
            Status history, Add status, Edit, Evaluation report and a red
            Delete candidate — so nothing on the page said what to do next, and
            the most emphatic thing on a candidate's profile was the control
            that destroys it.

            One primary (Add status: the action this page exists for), the
            rest as ghosts, and the two rare-and-irreversible ones (delete)
            behind the overflow menu. */}
        <div className="page-header candidate-hero-header">
        <div className="who-cell">
          <Avatar name={data.fullName} email={data.email} size="hero" />
          <div className="min-w-0">
            <h2 className="candidate-hero-name mb-1">{data.fullName}</h2>
            <div className="flex items-center gap-2 flex-wrap">
              <StatusBadge status={data.currentStatus} />
              {role && <span className="badge-role-pill">{role}</span>}
            </div>
          </div>
        </div>
        <div className="page-header__actions">
          {data.cvFiles.length > 0 && (
            <Button
              variant="ghost"
              className="btn-action-cv"
              disabled={loadingCvId !== null}
              onClick={() => openCvPreview(data.cvFiles[0].id, data.cvFiles[0].originalFileName)}
              title={`Preview original CV (${data.cvFiles[0].originalFileName})`}
            >
              <FileText size={15} strokeWidth={1.75} aria-hidden="true" />
              {loadingCvId !== null ? 'Loading…' : 'CV File'}
              {data.cvFiles.length > 1 && (
                <span className="count-chip">{data.cvFiles.length}</span>
              )}
            </Button>
          )}

          {/* Status History Slide-over Trigger */}
          <Button
            variant="ghost"
            className="btn-action-history"
            onClick={() => setShowHistoryDrawer(true)}
            title="View status change history & timeline"
          >
            <History size={15} strokeWidth={1.75} aria-hidden="true" />
            Status history
            {data.statusHistory.length > 0 && (
              <span className="count-chip">{data.statusHistory.length}</span>
            )}
          </Button>

          <Button
            variant="ghost"
            className="btn-action-eval"
            onClick={() => setShowReportDrawer(true)}
          >
            <ClipboardList size={15} strokeWidth={1.75} aria-hidden="true" />
            Evaluation report
          </Button>

          <ShareEvaluationsControl
            candidateId={candidateId}
            candidateName={data.fullName}
            className="contents"
          />

          {canWrite && !editing && (
            <Button write className="btn-action-advance" onClick={() => setAddingStatus(true)}>
              <Plus size={15} strokeWidth={2.25} aria-hidden="true" />
              Add status
            </Button>
          )}

          {/* Edit lives in here rather than in the row. It is a mode switch for
              the whole page, not a peer of the three read-only views beside it,
              and as a fifth button it pushed the row wide enough to crowd the
              one action this page is for. */}
          {((canWrite && !editing) || isAdminOrAbove) && (
            <RowActions label={`More actions for ${data.fullName}`}>
              {canWrite && !editing && (
                <RowAction write
                  icon={<Pencil size={15} strokeWidth={1.75} aria-hidden="true" />}
                  onClick={() => setEditing(true)}
                >
                  Edit profile
                </RowAction>
              )}
              {canWrite && !editing && isAdminOrAbove && <RowActionSeparator />}
              {isAdminOrAbove && (
                <RowAction write
                  icon={<Trash2 size={15} strokeWidth={1.75} aria-hidden="true" />}
                  tone="danger"
                  onClick={() => setConfirmDelete(true)}
                >
                  Delete candidate
                </RowAction>
              )}
            </RowActions>
          )}
        </div>
      </div>
      <CandidatePipelineStepper currentStatus={data.currentStatus} className="mt-1" />
    </div>

      {data.roleClosed && (
        <div className="alert-warning-soft">
          <strong>Job opening closed.</strong> This candidate's applied-for role ended
          {data.roleEndDate ? ` on ${new Date(data.roleEndDate).toLocaleString()}` : ''}. Profile
          edits and status changes are locked until an Admin extends the role's End Date in
          Configuration.
        </div>
      )}

      <ConfirmModal
        show={confirmDelete}
        title="Delete candidate"
        pending={deleteMutation.isPending}
        error={deleteMutation.isError ? 'Delete failed. Please try again.' : undefined}
        onCancel={() => setConfirmDelete(false)}
        onConfirm={() => {
          setEditing(false); // Edits go with the candidate, so there is nothing to ask about.
          deleteMutation.mutate();
        }}
      >
        Permanently delete <strong>{data.fullName}</strong>, along with their CV file(s) and full
        status history? This cannot be undone.
      </ConfirmModal>

      {/* Editing Mode */}
      {editing ? (
        <div className="detail-edit-column mx-auto">
          <SectionCard
            title="Edit profile"
            description="Changes are saved to the candidate record and the audit trail."
          >
            <ProfileEditor
              candidate={data}
              onSaved={() => {
                void queryClient.invalidateQueries({ queryKey: queryKeys.candidates.detail(candidateId) });
                void queryClient.invalidateQueries({ queryKey: queryKeys.candidates.all });
                setEditing(false);
              }}
              onCancel={() => setEditing(false)}
            />
          </SectionCard>
        </div>
      ) : (
        /* Full-Width Focused Candidate Profile Stack */
        <div className="candidate-detail-container w-full">
          <div className="card-stack candidate-profile-stack w-full">
            <ReadOnlyCandidateProfile
              candidate={data}
              showCvFiles={false}
              canEdit={canWrite}
              onSave={async (updates) => {
                await updateMutation.mutateAsync(updates);
              }}
            />
            {canWrite && <OfferCard candidate={data} />}
            {canWriteCandidates && <CandidateEmailsCard candidateId={candidateId} email={data.email} />}
          </div>
        </div>
      )}

      {cvPreview && (
        <CvPreviewDialog
          candidateId={candidateId}
          preview={cvPreview}
          onClose={() => setCvPreview(null)}
          search={cvSearch}
        />
      )}

      <EvaluationReportDrawer
        candidateId={candidateId}
        candidateName={data.fullName}
        role={role}
        open={showReportDrawer}
        onOpenChange={setShowReportDrawer}
      />

      {/* Status History Slide-over Offcanvas Drawer */}
      <Sheet open={showHistoryDrawer} onOpenChange={setShowHistoryDrawer}>
        <SheetContent>
        <SheetHeader>
          <SheetTitle className="flex items-center gap-2 h6 mb-0">
            <History size={18} className="text-brand" />
            <span className="font-semibold">Status History &amp; Timeline</span>
            <span className="badge bg-secondary-subtle text-text-soft px-2 py-0.5 rounded-full" style={{ fontSize: '11px' }}>
              {data.statusHistory.length} events
            </span>
          </SheetTitle>
        </SheetHeader>
        <SheetBody className="p-6 flex flex-col gap-4">
          {canWrite && (
            <div className="p-4 rounded-[var(--radius-lg)] bg-surface-muted border border-border border-subtle flex justify-between items-center">
              <div>
                <div className="text-[length:var(--text-sm)] font-semibold text-muted-foreground mb-1 uppercase" style={{ fontSize: '10.5px', letterSpacing: '0.04em' }}>
                  Current Stage
                </div>
                <StatusBadge status={data.currentStatus} />
              </div>
              <Button write
                size="sm"
 
                onClick={() => {
                  setShowHistoryDrawer(false);
                  setReturnToHistory(true);
                  setAddingStatus(true);
                }}
              >
                <Plus size={14} strokeWidth={2} aria-hidden="true" />
                <span className="ml-1">Advance Stage</span>
              </Button>
            </div>
          )}

          <div className="mt-1">
            <StatusTimeline
              history={data.statusHistory}
              canViewEvaluations={isAdminOrAbove}
              currentUserId={user?.id}
              canManageInterview={canWrite}
              onReschedule={setReschedulingInterviewId}
              onCancelInterview={setCancellingInterviewId}
            />
          </div>
        </SheetBody>
      </SheetContent>
</Sheet>

      {canWrite && (
        <AddStatusModal
          candidateId={candidateId}
          show={addingStatus}
          onHide={closeStatusDrawer}
          onAdded={() => {
            closeStatusDrawer();
            void queryClient.invalidateQueries({ queryKey: queryKeys.candidates.detail(candidateId) });
          }}
        />
      )}

      {canWrite && reschedulingInterviewId !== null && (
        <RescheduleInterviewModal
          interviewId={reschedulingInterviewId}
          candidateId={candidateId}
          candidateName={data.fullName}
          show
          onHide={() => setReschedulingInterviewId(null)}
        />
      )}

      {canWrite && cancellingInterviewId !== null && (
        <CancelInterviewModal
          interviewId={cancellingInterviewId}
          candidateId={candidateId}
          show
          onHide={() => setCancellingInterviewId(null)}
        />
      )}
    </Page>
  );
}

type ProfileFieldErrors = Partial<Record<'fullName' | 'email' | 'roleApplied' | 'relevantExperience' | 'referenceName' | 'referenceEmail', string>>;

function ProfileEditor({
  candidate,
  onSaved,
  onCancel,
}: {
  candidate: CandidateDetail;
  onSaved: () => void;
  onCancel: () => void;
}) {
  const { addToast } = useToast();
  const [form, setForm] = useState(candidate);
  const [skillIds, setSkillIds] = useState<number[]>(candidate.skillOptions.map((s) => s.id));
  const [fieldErrors, setFieldErrors] = useState<ProfileFieldErrors>({});
  const emailRef = useRef<HTMLInputElement>(null);

  // What the form was filled from. A refresh fills it again only while nothing was changed (#292).
  const [filledFrom, setFilledFrom] = useState(candidate);
  const dirty =
    JSON.stringify(form) !== JSON.stringify(filledFrom) ||
    JSON.stringify(skillIds) !== JSON.stringify(filledFrom.skillOptions.map((s) => s.id));

  useEffect(() => {
    if (dirty) return;
    setForm(candidate);
    setFilledFrom(candidate);
    setSkillIds(candidate.skillOptions.map((s) => s.id));
    // eslint-disable-next-line react-hooks/exhaustive-deps -- `dirty` is only read, a change of it must not refill the form
  }, [candidate]);

  const handleCancel = () => {
    setForm(candidate);
    setSkillIds(candidate.skillOptions.map((s) => s.id));
    setFieldErrors({});
    onCancel();
  };

  const { data: roleOptions = [] } = useQuery({
    queryKey: queryKeys.options.roles,
    queryFn: getActiveRoleOptions,
  });
  const { data: skillOptions = [] } = useQuery({
    queryKey: queryKeys.options.skills,
    queryFn: getActiveSkillOptions,
  });
  const { data: sourceOptions = [] } = useQuery({
    queryKey: queryKeys.options.sources,
    queryFn: getActiveSourceOptions,
  });

  const set = (field: keyof CandidateDetail, value: string) =>
    setForm((f) => ({ ...f, [field]: value }));

  const clearFE = (field: keyof ProfileFieldErrors) =>
    setFieldErrors((fe) => ({ ...fe, [field]: undefined }));

  const mutation = useMutation({
    mutationFn: () =>
      updateCandidate(candidate.id, {
        fullName: form.fullName,
        email: form.email,
        phone: form.phone || null,
        currentTitle: form.currentTitle || null,
        relevantExperience: form.relevantExperience.trim(),
        skills: form.skills || null,
        summary: form.summary || null,
        linkedInUrl: form.linkedInUrl || null,
        githubUrl: form.githubUrl || null,
        portfolioUrl: form.portfolioUrl || null,
        location: form.location || null,
        leetCodeUrl: form.leetCodeUrl || null,
        codeforcesUrl: form.codeforcesUrl || null,
        hackerRankUrl: form.hackerRankUrl || null,
        gitLabUrl: form.gitLabUrl || null,
        educations: form.educations || null,
        experiences: form.experiences || null,
        appliedRole: null,
        roleAppliedOptionId: form.roleAppliedOptionId,
        sourceOptionId: form.sourceOptionId,
        sourceDetail: form.sourceDetail || null,
        skillOptionIds: skillIds,
        isReferred: form.isReferred,
        referenceName: form.isReferred ? form.referenceName || null : null,
        referenceEmail: form.isReferred ? form.referenceEmail || null : null,
        referenceEmployeeId: form.isReferred ? form.referenceEmployeeId || null : null,
      }),
    onSuccess: () => {
      addToast('Profile saved successfully.');
      onSaved();
    },
    onError: (err) => {
      if (isAxiosError(err) && err.response?.status === 409) {
        // The only conflict here is the email (#287). Say so where it can be fixed: the Save button is far below it.
        setFieldErrors({ email: serverErrorMessage(err, 'Another candidate already has this email.') });
        emailRef.current?.focus();
        return;
      }
      addToast(serverErrorMessage(err, 'Save failed. Please try again.'), 'danger');
    },
  });

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const errs: ProfileFieldErrors = {};
    if (!form.fullName.trim()) errs.fullName = 'Full name is required.';
    if (!EMAIL_REGEX.test(form.email.trim())) errs.email = 'A valid email address is required.';
    if (!form.relevantExperience?.trim()) errs.relevantExperience = 'Relevant experience is required.';
    if (!form.roleAppliedOptionId) errs.roleApplied = 'Role applied for is required.';
    if (form.isReferred && !form.referenceName?.trim())
      errs.referenceName = 'Reference name is required.';
    if (form.isReferred && !EMAIL_REGEX.test((form.referenceEmail ?? '').trim()))
      errs.referenceEmail = 'A valid reference email is required.';
    if (Object.keys(errs).length > 0) {
      setFieldErrors(errs);
      return;
    }
    setFieldErrors({});
    mutation.mutate();
  };

  return (
    <form onSubmit={handleSubmit} noValidate>
      <UnsavedChangesGuard when={dirty && !mutation.isSuccess} message={<>Your changes to <strong>{candidate.fullName}</strong> have not been saved.</>} />
      <fieldset className="border-0 p-0 m-0">
      <div className="grid grid-cols-12 gap-6">
        <div className="col-span-12 md:col-span-6">
          <Label>Full name <Req /></Label>
          <Input
            maxLength={FIELD_LIMITS.fullName}
            value={form.fullName}
            onChange={(e) => { set('fullName', e.target.value); clearFE('fullName'); }}
            aria-invalid={!!fieldErrors.fullName || undefined}
          />
          {fieldErrors.fullName ? <p className="text-[length:var(--text-sm)] text-[var(--danger-text)]">{fieldErrors.fullName}</p> : null}
        </div>
        <div className="col-span-12 md:col-span-6">
          <Label htmlFor="profile-email">Email <Req /></Label>
          <Input
            id="profile-email"
            ref={emailRef}
            aria-describedby={fieldErrors.email ? 'profile-email-error' : undefined}
            maxLength={FIELD_LIMITS.email}
            value={form.email}
            onChange={(e) => { set('email', e.target.value); clearFE('email'); }}
            aria-invalid={!!fieldErrors.email || undefined}
          />
          {fieldErrors.email ? <p id="profile-email-error" className="text-[length:var(--text-sm)] text-[var(--danger-text)]">{fieldErrors.email}</p> : null}
        </div>
        <div className="col-span-12 md:col-span-6">
          <Label>Phone</Label>
          <Input maxLength={FIELD_LIMITS.phone} value={form.phone ?? ''} onChange={(e) => set('phone', e.target.value)} />
        </div>
        <div className="col-span-12 md:col-span-6">
          <Label>Location</Label>
          <Input
            maxLength={FIELD_LIMITS.location}
            value={form.location ?? ''}
            placeholder="e.g. Dhaka, Bangladesh"
            onChange={(e) => set('location', e.target.value)}
          />
        </div>
        <div className="col-span-12 md:col-span-6">
          <Label>Current title</Label>
          <Input
            maxLength={FIELD_LIMITS.currentTitle}
            value={form.currentTitle ?? ''}
            onChange={(e) => set('currentTitle', e.target.value)}
          />
        </div>
        <div className="col-span-12 md:col-span-6">
          <Label>Relevant Experience <Req /></Label>
          <Input
            maxLength={FIELD_LIMITS.relevantExperience}
            value={form.relevantExperience ?? ''}
            placeholder="e.g. 3 Years"
            onChange={(e) => { set('relevantExperience', e.target.value); clearFE('relevantExperience'); }}
            aria-invalid={!!fieldErrors.relevantExperience || undefined}
          />
          {fieldErrors.relevantExperience ? <p className="text-[length:var(--text-sm)] text-[var(--danger-text)]">{fieldErrors.relevantExperience}</p> : null}
        </div>
        <div className="col-span-12 md:col-span-6">
          <Label>LinkedIn URL</Label>
          <Input
            maxLength={FIELD_LIMITS.url}
            value={form.linkedInUrl ?? ''}
            onChange={(e) => set('linkedInUrl', e.target.value)}
          />
        </div>
        <div className="col-span-12 md:col-span-6">
          <Label>GitHub URL</Label>
          <Input
            maxLength={FIELD_LIMITS.url}
            value={form.githubUrl ?? ''}
            onChange={(e) => set('githubUrl', e.target.value)}
          />
        </div>
        <div className="col-span-12 md:col-span-6">
          <Label>GitLab URL</Label>
          <Input
            maxLength={FIELD_LIMITS.url}
            value={form.gitLabUrl ?? ''}
            onChange={(e) => set('gitLabUrl', e.target.value)}
          />
        </div>
        <div className="col-span-12 md:col-span-6">
          <Label>LeetCode Profile</Label>
          <Input
            maxLength={FIELD_LIMITS.url}
            value={form.leetCodeUrl ?? ''}
            placeholder="https://leetcode.com/u/..."
            onChange={(e) => set('leetCodeUrl', e.target.value)}
          />
        </div>
        <div className="col-span-12 md:col-span-6">
          <Label>Codeforces Profile</Label>
          <Input
            maxLength={FIELD_LIMITS.url}
            value={form.codeforcesUrl ?? ''}
            placeholder="https://codeforces.com/profile/..."
            onChange={(e) => set('codeforcesUrl', e.target.value)}
          />
        </div>
        <div className="col-span-12 md:col-span-6">
          <Label>HackerRank Profile</Label>
          <Input
            maxLength={FIELD_LIMITS.url}
            value={form.hackerRankUrl ?? ''}
            placeholder="https://hackerrank.com/profile/..."
            onChange={(e) => set('hackerRankUrl', e.target.value)}
          />
        </div>
        <div className="col-span-12 md:col-span-6">
          <Label>Portfolio website</Label>
          <Input
            maxLength={FIELD_LIMITS.url}
            value={form.portfolioUrl ?? ''}
            onChange={(e) => set('portfolioUrl', e.target.value)}
          />
        </div>
        <div className="col-span-12 md:col-span-6">
          <Label>Role applied for <Req /></Label>
          <SearchableSelect
            options={roleOptions}
            value={form.roleAppliedOptionId}
            onChange={(roleAppliedOptionId) => { setForm((f) => ({ ...f, roleAppliedOptionId })); clearFE('roleApplied'); }}
            placeholder="Search roles…"
            aria-invalid={!!fieldErrors.roleApplied || undefined}
          />
          {fieldErrors.roleApplied && (
            <div className="invalid-feedback block">{fieldErrors.roleApplied}</div>
          )}
        </div>
        <div className="col-span-12 md:col-span-6">
          <Label>Source</Label>
          <SearchableSelect
            options={sourceOptions}
            value={form.sourceOptionId}
            onChange={(sourceOptionId) => setForm((f) => ({ ...f, sourceOptionId }))}
            placeholder="Where did this candidate come from?"
          />
        </div>
        <div className="col-span-12 md:col-span-6">
          <Label>Source detail</Label>
          <Input
            maxLength={FIELD_LIMITS.sourceDetail}
            value={form.sourceDetail ?? ''}
            onChange={(e) => set('sourceDetail', e.target.value)}
            placeholder="Agency, campaign or board name"
          />
        </div>
        <div className="col-span-12 md:col-span-12">
          <Label>Skills</Label>
          <SearchableMultiSelect
            options={skillOptions}
            value={skillIds}
            onChange={setSkillIds}
            placeholder="Search skills…"
          />
        </div>
        <div className="col-span-12 md:col-span-12">
          <Label>Skills summary (from CV)</Label>
          <Textarea
            rows={2}
            value={form.skills ?? ''}
            onChange={(e) => set('skills', e.target.value)}
          />
        </div>
        <div className="col-span-12 md:col-span-12">
          <Label>Summary</Label>
          <Textarea
            rows={3}
            value={form.summary ?? ''}
            onChange={(e) => set('summary', e.target.value)}
          />
        </div>

        <div className="col-span-12 md:col-span-12">
          <hr className="mb-2" />
          <CheckboxField id="is-referred-edit" label="Referred by an employee" checked={form.isReferred} onCheckedChange={(checked) => setForm((f) => ({ ...f, isReferred: checked }))} />
        </div>
        {form.isReferred && (
          <div className="col-span-12">
            <ReferrerLookupField
              value={{ name: form.referenceName ?? '', email: form.referenceEmail ?? '', employeeId: form.referenceEmployeeId ?? '' }}
              onChange={(r) => {
                setForm((f) => ({ ...f, referenceName: r.name, referenceEmail: r.email, referenceEmployeeId: r.employeeId }));
                clearFE('referenceName');
                clearFE('referenceEmail');
              }}
              errors={{ name: fieldErrors.referenceName, email: fieldErrors.referenceEmail }}
            />
          </div>
        )}
      </div>
      </fieldset>

      <div className="form-actions">
        <Button write type="submit" disabled={mutation.isPending}>
          {mutation.isPending ? 'Saving…' : 'Save changes'}
        </Button>
        <Button variant="outline" type="button" disabled={mutation.isPending} onClick={handleCancel}>
          Cancel
        </Button>
      </div>
    </form>
  );
}

