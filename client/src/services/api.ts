import axios, { isAxiosError, type InternalAxiosRequestConfig } from 'axios';
import { endSession, sessionExpired } from './session';
import type {
  AssignableUser,
  AuditLogEntry,
  AuditQuery,
  CVDraft,
  ImportCandidateResult,
  CandidateDetail,
  CandidateEmail,
  EvaluationItem,
  Scorecard,
  ScorecardScore,
  HrDirectorySettings,
  MaintenanceStatus,
  ReferrerOptions,
  CandidateEmailOption,
  CandidateEmailTemplates,
  CandidateEvaluationReport,
  CreateEvaluationSharesPayload,
  CreateEvaluationSharesResult,
  EvaluationShare,
  ShareOptions,
  SharedEvaluationSummary,
  CandidateSourceOption,
  ChangePasswordPayload,
  EmailSettings,
  UpsertEmailSettings,
  TestEmailResult,
  OutboundEmail,
  OutboundEmailQuery,
  ResendEmailResult,
  SlackSettings,
  UpsertSlackSettings,
  UserGuide,
  CreateCandidatePayload,
  CreateUserPayload,
  DashboardData,
  DashboardKpis,
  ApplicationsSummary,
  StatusCount,
  TrendPoint,
  JobOpening,
  DuplicateCandidate,
  InterviewDetail,
  InterviewSchedule,
  ReschedulePayload,
  InterviewEvaluation,
  LoginPayload,
  LoginResult,
  MyInterview,
  MyInterviewHistory,
  MyInterviewTab,
  NotificationList,
  PagedResult,
  CandidateListItem,
  ResetPasswordPayload,
  RoleAppliedOption,
  DeleteRoleResult,
  SkillOption,
  InterviewTypeOption,
  JobOpeningOption,
  JobOpeningOptionKind,
  StatusOption,
  StatusChangePayload,
  StatusHistoryEntry,
  UpdateCandidatePayload,
  UpdateUserPayload,
  UpsertEvaluationPayload,
  UpsertOptionPayload,
  EvaluationRubric,
  UpsertEvaluationRubricPayload,
  UserListItem,
  Offer,
  CreateOfferPayload,
  UpdateOfferPayload,
  ReviewOfferApprovalPayload,
  OfferDecisionPayload,
  OfferMetrics,
  AnalyticsFilterParams,
  RecruitingAnalyticsSummary,
  CandidateDraft,
  DraftBatchSummary,
  DraftsFilterParams,
  PagedDraftsResult,
  UpdateCandidateDraftRequest,
  ExperienceEstimateItem,
  ExperienceEstimateResult,
  ApproveCandidateDraftRequest,
  BulkApproveDraftsRequest,
  SkippedDraft,
  BulkDiscardDraftsRequest,
} from '../types';

// Same-origin path, built from import.meta.env.BASE_URL ("/" locally, where the
// Vite proxy below forwards /api to the backend; "/ats/" in the container build,
// where the gateway routes /ats/api/* to this app's own backend). Yields '/api'
// or '/ats/api' — no trailing slash, matching every call site's leading-slash form.
const baseURL = `${import.meta.env.BASE_URL}api`;
// withCredentials so the httpOnly refresh-token cookie rides along on /auth/* calls.
const api = axios.create({ baseURL, withCredentials: true });

// The short-lived access token lives only in memory (not localStorage) to reduce
// XSS exposure. Session persistence across reloads comes from the httpOnly refresh
// cookie via refreshSession().
let accessToken: string | null = null;
// Whose token that is. The refresh cookie is shared by all tabs, so another tab can sign in as someone else (#281).
let sessionUserId: number | null = null;
export const getAccessToken = () => accessToken;

// Counts the times this tab was signed out, so a renewal still under way then cannot sign it back in (#284).
let timesForgotten = 0;
/** Drops the access token. Used when signing out, here or in another tab. */
export const forgetSession = () => {
  accessToken = null;
  sessionUserId = null;
  timesForgotten++;
  refreshing = null;
};

/**
 * Runs `work` while no other tab renews or ends the shared session (#284). Browsers have locks only on HTTPS and localhost;
 * elsewhere the server's short grace period for a replaced token does the job alone.
 */
const oneTabAtATime = <T>(work: () => Promise<T>): Promise<T> =>
  'locks' in navigator ? navigator.locks.request('rg-session', work) : work();

interface RetriableConfig extends InternalAxiosRequestConfig {
  _retry?: boolean;
  /** Who was signed in when the request was made. Only that person may have it repeated. */
  _askedBy?: number | null;
}

// Attach the in-memory access token to every request.
api.interceptors.request.use((cfg: RetriableConfig) => {
  if (cfg._askedBy === undefined) cfg._askedBy = sessionUserId;
  if (accessToken) cfg.headers.Authorization = `Bearer ${accessToken}`;
  return cfg;
});

const isAuthUrl = (url?: string) =>
  !!url && (url.includes('/auth/login') || url.includes('/auth/refresh') || url.includes('/auth/logout'));

let refreshing: Promise<LoginResult | null> | null = null;

/** Renews the session, or gives null when there is none. Calls made while one is under way share its answer. */
export const refreshSession = (): Promise<LoginResult | null> => {
  if (refreshing) return refreshing;
  const mine = renew().finally(() => {
    if (refreshing === mine) refreshing = null;
  });
  refreshing = mine;
  return mine;
};

const renew = async (canWait = true): Promise<LoginResult | null> => {
  const startedAt = timesForgotten;
  try {
    const { data } = await oneTabAtATime(() =>
      axios.post<LoginResult>(`${baseURL}/auth/refresh`, null, { withCredentials: true }),
    );
    if (timesForgotten !== startedAt) return null;
    accessToken = data.token;
    sessionUserId = data.userId;
    return data;
  } catch (err) {
    // Too many refreshes from this address (#267). The session is still good, so wait as told and ask once more
    // instead of signing the person out.
    if (canWait && isAxiosError(err) && err.response?.status === 429) {
      const seconds = Number(err.response.data?.retryAfterSeconds) || 60;
      await new Promise((resolve) => setTimeout(resolve, Math.min(seconds, 60) * 1000));
      return timesForgotten === startedAt ? renew(false) : null;
    }
    if (timesForgotten === startedAt) {
      accessToken = null;
      sessionUserId = null;
    }
    return null;
  }
};

// On 401, try a single silent refresh and replay the request; otherwise the session is over.
api.interceptors.response.use(
  (res) => res,
  async (err) => {
    const original = err.config as RetriableConfig | undefined;
    const status = isAxiosError(err) ? err.response?.status : undefined;

    if (status === 401 && original && !original._retry && !isAuthUrl(original.url)) {
      original._retry = true;
      const result = await refreshSession();

      // Sent while nobody was signed in, between two people. Nobody may have it repeated.
      if (result && original._askedBy == null) return Promise.reject(err);
      if (result && result.userId !== original._askedBy) {
        // This page belongs to the person before. Start over as the new one, and never send the old one's request as them.
        endSession();
        window.location.assign(import.meta.env.BASE_URL);
        return Promise.reject(err);
      }
      if (result) {
        original.headers.Authorization = `Bearer ${result.token}`;
        return api(original);
      }
      sessionExpired(); // AuthProvider shows the login page, which brings the person back here.
    }
    return Promise.reject(err);
  }
);

export const login = async (payload: LoginPayload): Promise<LoginResult> => {
  const { data } = await oneTabAtATime(() => api.post<LoginResult>('/auth/login', payload));
  accessToken = data.token;
  sessionUserId = data.userId;
  return data;
};

export const logout = async (): Promise<void> => {
  try {
    await oneTabAtATime(() => api.post('/auth/logout'));
  } catch {
    // ignore network errors on logout
  }
  forgetSession();
};

export const changePassword = async (payload: ChangePasswordPayload): Promise<LoginResult> => {
  const { data } = await oneTabAtATime(() => api.post<LoginResult>('/auth/change-password', payload));
  return data;
};

// ----- User management (SuperAdmin only) -----
export const getUsers = async (): Promise<UserListItem[]> => {
  const { data } = await api.get<UserListItem[]>('/users');
  return data;
};

export const createUser = async (payload: CreateUserPayload): Promise<UserListItem> => {
  const { data } = await api.post<UserListItem>('/users', payload);
  return data;
};

export const updateUser = async (id: number, payload: UpdateUserPayload): Promise<UserListItem> => {
  const { data } = await api.put<UserListItem>(`/users/${id}`, payload);
  return data;
};

export const resetUserPassword = async (id: number, payload: ResetPasswordPayload): Promise<void> => {
  await api.post(`/users/${id}/reset-password`, payload);
};

/**
 * Where a CV is fetched from. A grantee has no candidate-scoped access, so a shared view uses the
 * grant-checked endpoint instead (#186); everyone else keeps the candidate one.
 */
const cvPath = (candidateId: number, fileId: number, shared: boolean) =>
  shared
    ? `/shared-evaluations/candidates/${candidateId}/cv/${fileId}`
    : `/candidates/${candidateId}/cv/${fileId}`;

/**
 * Downloads a candidate's stored CV file with the auth token attached, then
 * triggers a browser save/open. (A plain <a href> can't send the bearer token.)
 */
export const downloadCvFile = async (
  candidateId: number,
  fileId: number,
  shared = false
): Promise<void> => {
  const res = await api.get(cvPath(candidateId, fileId, shared), { responseType: 'blob' });
  saveBlob(res.data as Blob, res.headers['content-disposition'] as string | undefined, 'cv');
};

/** Saves a downloaded blob under the file name from its Content-Disposition, or the fallback. */
function saveBlob(blob: Blob, contentDisposition: string | undefined, fallbackName: string): void {
  let filename = fallbackName;
  if (contentDisposition) {
    const m = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(contentDisposition);
    if (m) filename = decodeURIComponent(m[1]);
  }

  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = filename;
  document.body.appendChild(a);
  a.click();
  a.remove();
  URL.revokeObjectURL(url);
}

export type CreateCandidateResult =
  | { kind: 'created'; candidate: CandidateDetail }
  | { kind: 'duplicate'; duplicate: DuplicateCandidate };

export const uploadCV = async (
  file: File,
  batchId?: string,
  fileIndex?: number,
  totalFiles?: number,
  batchName?: string,
  roleAppliedOptionId?: number,
  /** OCR text of a scanned PDF, read in the browser; the server uses it only when the file has no text of its own. */
  ocrText?: string
): Promise<CVDraft> => {
  const form = new FormData();
  form.append('file', file);
  if (ocrText) form.append('ocrText', ocrText);
  if (batchId) form.append('batchId', batchId);
  if (batchName) form.append('batchName', batchName);
  if (roleAppliedOptionId != null) form.append('roleAppliedOptionId', roleAppliedOptionId.toString());
  if (fileIndex != null) form.append('fileIndex', fileIndex.toString());
  if (totalFiles != null) form.append('totalFiles', totalFiles.toString());
  const { data } = await api.post<CVDraft>('/cvupload', form);
  return data;
};

/** Admin and Super Admin only: the import template, whose comments explain how to fill it in. */
export const downloadImportTemplate = async (): Promise<void> => {
  const res = await api.get('/candidate-import/template', { responseType: 'blob' });
  saveBlob(res.data as Blob, res.headers['content-disposition'] as string | undefined, 'candidate-import-template.json');
};

/** Admin and Super Admin only: one entry of a JSON import file, with the CV it names, becomes a Pending draft. */
export const importJsonCandidate = async (
  entry: Record<string, unknown>,
  file: File,
  batchId?: string,
  fileIndex?: number,
  totalFiles?: number,
  batchName?: string,
  roleAppliedOptionId?: number
): Promise<ImportCandidateResult> => {
  const form = new FormData();
  form.append('entry', JSON.stringify(entry));
  form.append('file', file);
  if (batchId) form.append('batchId', batchId);
  if (batchName) form.append('batchName', batchName);
  if (roleAppliedOptionId != null) form.append('roleAppliedOptionId', roleAppliedOptionId.toString());
  if (fileIndex != null) form.append('fileIndex', fileIndex.toString());
  if (totalFiles != null) form.append('totalFiles', totalFiles.toString());
  const { data } = await api.post<ImportCandidateResult>('/candidate-import', form);
  return data;
};

// Candidate Drafts Staging & Review API
export const getCandidateDrafts = async (params?: DraftsFilterParams): Promise<PagedDraftsResult> => {
  const { data } = await api.get<PagedDraftsResult>('/candidate-drafts', { params });
  return data;
};

export const getCandidateDraft = async (id: number): Promise<CandidateDraft> => {
  const { data } = await api.get<CandidateDraft>(`/candidate-drafts/${id}`);
  return data;
};

export const getDraftBatches = async (): Promise<DraftBatchSummary[]> => {
  const { data } = await api.get<DraftBatchSummary[]>('/candidate-drafts/batches');
  return data;
};

export const updateCandidateDraft = async (
  id: number,
  payload: UpdateCandidateDraftRequest
): Promise<CandidateDraft> => {
  const { data } = await api.put<CandidateDraft>(`/candidate-drafts/${id}`, payload);
  return data;
};

export const estimateDraftExperience = async (
  experiences: ExperienceEstimateItem[]
): Promise<ExperienceEstimateResult> => {
  const { data } = await api.post<ExperienceEstimateResult>('/candidate-drafts/estimate-experience', { experiences });
  return data;
};

export type ApproveDraftResult =
  | { kind: 'approved'; candidateId: number; message: string }
  | { kind: 'duplicate'; duplicate: DuplicateCandidate };

/** A duplicate email is an answer to act on, like in createCandidate. A draft that is already finished is an error. */
export const approveCandidateDraft = async (
  id: number,
  payload: ApproveCandidateDraftRequest
): Promise<ApproveDraftResult> => {
  try {
    const { data } = await api.post<{ candidateId: number; message: string }>(`/candidate-drafts/${id}/approve`, payload);
    return { kind: 'approved', ...data };
  } catch (err) {
    // Both are a 409. Only the duplicate has a body with `existing`; the other is a plain sentence (#268).
    if (isAxiosError(err) && err.response?.status === 409 && typeof err.response.data === 'object') {
      return { kind: 'duplicate', duplicate: err.response.data as DuplicateCandidate };
    }
    throw err;
  }
};

/** Every requested draft is either approved or in `skipped` with the reason. */
export const bulkApproveCandidateDrafts = async (
  payload: BulkApproveDraftsRequest
): Promise<{ approvedCount: number; candidateIds: number[]; skipped: SkippedDraft[] }> => {
  const { data } = await api.post<{ approvedCount: number; candidateIds: number[]; skipped: SkippedDraft[] }>(
    '/candidate-drafts/bulk-approve',
    payload
  );
  return data;
};

export const discardCandidateDraft = async (id: number): Promise<{ message: string }> => {
  const { data } = await api.post<{ message: string }>(`/candidate-drafts/${id}/discard`);
  return data;
};

/** Permanently deletes a Discarded draft (and its CV file). */
export const deleteCandidateDraft = async (id: number): Promise<void> => {
  await api.delete(`/candidate-drafts/${id}`);
};

export const bulkDeleteCandidateDrafts = async (
  payload: BulkDiscardDraftsRequest
): Promise<{ deletedCount: number }> => {
  const { data } = await api.post<{ deletedCount: number }>('/candidate-drafts/bulk-delete', payload);
  return data;
};

export const bulkDiscardCandidateDrafts = async (
  payload: BulkDiscardDraftsRequest
): Promise<{ discardedCount: number }> => {
  const { data } = await api.post<{ discardedCount: number }>(
    '/candidate-drafts/bulk-discard',
    payload
  );
  return data;
};

// Org-wide dashboard figures (all roles, no owner scope).
export const getDashboardKpis = async (): Promise<DashboardKpis> => {
  const { data } = await api.get<DashboardKpis>('/dashboard/kpis');
  return data;
};

export const getStatusBreakdown = async (): Promise<StatusCount[]> => {
  const { data } = await api.get<StatusCount[]>('/dashboard/status-breakdown');
  return data;
};

export const getApplicationsTrend = async (days = 30): Promise<TrendPoint[]> => {
  const { data } = await api.get<TrendPoint[]>('/dashboard/applications-trend', { params: { days } });
  return data;
};

// The trend's headline: totals for the same window and the one before it.
export const getApplicationsSummary = async (days = 30): Promise<ApplicationsSummary> => {
  const { data } = await api.get<ApplicationsSummary>('/dashboard/applications-summary', { params: { days } });
  return data;
};

export const getJobOpenings = async (): Promise<JobOpening[]> => {
  const { data } = await api.get<JobOpening[]>('/dashboard/job-openings');
  return data;
};

// Owner-scoped remainder (by-role / top-skills / upcoming / activity).
export const getDashboard = async (roleId?: number): Promise<DashboardData> => {
  const { data } = await api.get<DashboardData>('/dashboard', {
    params: roleId ? { roleId } : undefined,
  });
  return data;
};

export const getCandidates = async (
  params: {
    search?: string;
    status?: string;
    roleId?: number;
    skillIds?: string; // CSV of skill-option ids
    referred?: boolean;
    /** Dashboard pipeline bucket: recommended | rejected | in-process | new-this-week. */
    bucket?: string;
    sort?: string; // name | status | added
    dir?: string; // asc | desc
    page?: number;
    pageSize?: number;
    batch?: string;
  }
): Promise<PagedResult<CandidateListItem>> => {
  const { data } = await api.get<PagedResult<CandidateListItem>>('/candidates', { params });
  return data;
};

export const getCandidateBatches = async (): Promise<string[]> => {
  const { data } = await api.get<string[]>('/candidates/batches');
  return data;
};

// Candidate evaluation report — all interviewers' full rubrics + aggregates (Recruiter+).
export const getCandidateEvaluationReport = async (id: number): Promise<CandidateEvaluationReport> => {
  const { data } = await api.get<CandidateEvaluationReport>(`/candidates/${id}/evaluation-report`);
  return data;
};

export const getCandidate = async (id: number): Promise<CandidateDetail> => {
  const { data } = await api.get<CandidateDetail>(`/candidates/${id}`);
  return data;
};

// ----- Audit trail (Admin+) -----
export const getAuditLog = async (query: AuditQuery): Promise<PagedResult<AuditLogEntry>> => {
  const { data } = await api.get<PagedResult<AuditLogEntry>>('/audit', { params: query });
  return data;
};

/** Distinct applied-role values already in use, for the role suggestions dropdown. */
export const getCandidateRoles = async (): Promise<string[]> => {
  const { data } = await api.get<string[]>('/candidates/roles');
  return data;
};

export const getStatusOptions = async (): Promise<StatusOption[]> => {
  const { data } = await api.get<StatusOption[]>('/status-options');
  return data;
};

export const getInitialStatusOptions = async (): Promise<StatusOption[]> => {
  const { data } = await api.get<StatusOption[]>('/status-options/initial');
  return data;
};

export const getNextStatusOptions = async (candidateId: number): Promise<StatusOption[]> => {
  const { data } = await api.get<StatusOption[]>(`/status-options/next/${candidateId}`);
  return data;
};

export const createCandidate = async (
  payload: CreateCandidatePayload
): Promise<CreateCandidateResult> => {
  try {
    const { data } = await api.post<CandidateDetail>('/candidates', payload);
    return { kind: 'created', candidate: data };
  } catch (err) {
    if (isAxiosError(err) && err.response?.status === 409) {
      return { kind: 'duplicate', duplicate: err.response.data as DuplicateCandidate };
    }
    throw err;
  }
};

export const updateCandidate = async (id: number, payload: UpdateCandidatePayload): Promise<CandidateDetail> => {
  const { data } = await api.put<CandidateDetail>(`/candidates/${id}`, payload);
  return data;
};

export const addStatus = async (id: number, payload: StatusChangePayload): Promise<StatusHistoryEntry> => {
  const { data } = await api.post<StatusHistoryEntry>(`/candidates/${id}/status`, payload);
  return data;
};

export const deleteCandidate = async (id: number): Promise<void> => {
  await api.delete(`/candidates/${id}`);
};

// ----- Configuration: Role Applied options -----
// Active role/skill lookups for the candidate create/edit forms — reachable by Recruiters
// (the /config/* management endpoints are Admin+ only).
export const getActiveRoleOptions = async (): Promise<RoleAppliedOption[]> => {
  const { data } = await api.get<RoleAppliedOption[]>('/candidates/role-options');
  return data;
};

export const getActiveSkillOptions = async (): Promise<SkillOption[]> => {
  const { data } = await api.get<SkillOption[]>('/candidates/skill-options');
  return data;
};

/** Active candidate sources for the candidate forms — reachable by Recruiters, unlike /config/*. */
export const getActiveSourceOptions = async (): Promise<CandidateSourceOption[]> => {
  const { data } = await api.get<CandidateSourceOption[]>('/candidates/source-options');
  return data;
};

// Roles for the candidate-list role filter — includes inactive roles, scoped to the caller
// (Admin+ get all; a Recruiter gets their assigned roles). Distinct from getActiveRoleOptions,
// which is active-only for the create/edit form.
export const getCandidateFilterRoleOptions = async (): Promise<RoleAppliedOption[]> => {
  const { data } = await api.get<RoleAppliedOption[]>('/candidates/role-filter-options');
  return data;
};

/** All pipeline jobs/openings for view-only overview — accessible to Recruiters & Admins. */
export const getPipelineJobs = async (): Promise<RoleAppliedOption[]> => {
  const { data } = await api.get<RoleAppliedOption[]>('/candidates/jobs');
  return data;
};

export const getRoleOptions = async (includeInactive = false): Promise<RoleAppliedOption[]> => {
  const { data } = await api.get<RoleAppliedOption[]>('/config/roles', { params: { includeInactive } });
  return data;
};

/** Users who may be assigned as a job opening's recruiter (Recruiter role or higher) — a
 *  narrower list than getAssignableUsers, which answers the interviewer question. */
export const getRecruiterOptions = async (): Promise<AssignableUser[]> => {
  const { data } = await api.get<AssignableUser[]>('/config/recruiter-options');
  return data;
};

export const createRoleOption = async (payload: UpsertOptionPayload): Promise<RoleAppliedOption> => {
  const { data } = await api.post<RoleAppliedOption>('/config/roles', payload);
  return data;
};

export const updateRoleOption = async (id: number, payload: UpsertOptionPayload): Promise<RoleAppliedOption> => {
  const { data } = await api.put<RoleAppliedOption>(`/config/roles/${id}`, payload);
  return data;
};

export const deleteRoleOption = async (id: number): Promise<DeleteRoleResult> => {
  const { data } = await api.delete<DeleteRoleResult>(`/config/roles/${id}`);
  return data;
};

// ----- Configuration: Email / SMTP settings (SuperAdmin) -----
export const getEmailSettings = async (): Promise<EmailSettings> => {
  const { data } = await api.get<EmailSettings>('/config/email');
  return data;
};

export const saveEmailSettings = async (payload: UpsertEmailSettings): Promise<EmailSettings> => {
  const { data } = await api.put<EmailSettings>('/config/email', payload);
  return data;
};

export const sendTestEmail = async (toEmail: string): Promise<TestEmailResult> => {
  const { data } = await api.post<TestEmailResult>('/config/email/test', { toEmail });
  return data;
};

// ----- Employee directory (#157) -----
export const searchReferrers = async (q: string): Promise<ReferrerOptions> => {
  const { data } = await api.get<ReferrerOptions>('/candidates/referrer-options', { params: { q } });
  return data;
};

export const getReferrer = async (employeeId: string): Promise<ReferrerOptions> => {
  const { data } = await api.get<ReferrerOptions>(`/candidates/referrer-options/${encodeURIComponent(employeeId)}`);
  return data;
};

// ----- Maintenance mode -----
export const getMaintenance = async (): Promise<MaintenanceStatus> => {
  const { data } = await api.get<MaintenanceStatus>('/maintenance');
  return data;
};

export const setMaintenance = async (enabled: boolean): Promise<MaintenanceStatus> => {
  const { data } = await api.put<MaintenanceStatus>('/maintenance', { enabled });
  return data;
};

export const getHrDirectorySettings = async (): Promise<HrDirectorySettings> => {
  const { data } = await api.get<HrDirectorySettings>('/config/hr-directory');
  return data;
};

/** A null key keeps the stored one. */
export const saveHrDirectorySettings = async (payload: {
  enabled: boolean;
  baseUrl: string | null;
  apiKey: string | null;
}): Promise<HrDirectorySettings> => {
  const { data } = await api.put<HrDirectorySettings>('/config/hr-directory', payload);
  return data;
};

export const testHrDirectory = async (): Promise<{ ok: boolean; error: string | null }> => {
  const { data } = await api.post<{ ok: boolean; error: string | null }>('/config/hr-directory/test');
  return data;
};

// ----- Candidate emails (#15) -----
export const getCandidateEmailTemplates = async (): Promise<CandidateEmailTemplates> => {
  const { data } = await api.get<CandidateEmailTemplates>('/config/candidate-emails');
  return data;
};

export const saveCandidateEmailTemplate = async (
  key: string,
  payload: { subject: string; body: string; enabled: boolean }
): Promise<CandidateEmailTemplates> => {
  const { data } = await api.put<CandidateEmailTemplates>(`/config/candidate-emails/${key}`, payload);
  return data;
};

export const getCandidateEmailOptions = async (): Promise<CandidateEmailOption[]> => {
  const { data } = await api.get<CandidateEmailOption[]>('/candidates/email-options');
  return data;
};

export const getCandidateEmails = async (candidateId: number): Promise<CandidateEmail[]> => {
  const { data } = await api.get<CandidateEmail[]>(`/candidates/${candidateId}/emails`);
  return data;
};

export const getCandidateEmailDraft = async (
  candidateId: number,
  template: string
): Promise<{ subject: string; body: string }> => {
  const { data } = await api.get<{ subject: string; body: string }>(`/candidates/${candidateId}/emails/draft`, {
    params: { template },
  });
  return data;
};

/** Queues an email and returns the updated log. */
export const sendCandidateEmail = async (
  candidateId: number,
  payload: { templateKey: string | null; subject: string; body: string }
): Promise<CandidateEmail[]> => {
  const { data } = await api.post<CandidateEmail[]>(`/candidates/${candidateId}/emails`, payload);
  return data;
};

export const resendCandidateEmail = async (candidateId: number, emailId: number): Promise<CandidateEmail[]> => {
  const { data } = await api.post<CandidateEmail[]>(`/candidates/${candidateId}/emails/${emailId}/resend`);
  return data;
};

// ----- Configuration: Email delivery log (SuperAdmin) -----
export const getEmailOutbox = async (query: OutboundEmailQuery): Promise<PagedResult<OutboundEmail>> => {
  const { data } = await api.get<PagedResult<OutboundEmail>>('/config/email/outbox', { params: query });
  return data;
};

export const resendEmail = async (id: number): Promise<ResendEmailResult> => {
  const { data } = await api.post<ResendEmailResult>(`/config/email/outbox/${id}/resend`);
  return data;
};

// ----- Configuration: Slack settings (SuperAdmin) -----
export const getSlackSettings = async (): Promise<SlackSettings> => {
  const { data } = await api.get<SlackSettings>('/config/slack');
  return data;
};

export const saveSlackSettings = async (payload: UpsertSlackSettings): Promise<SlackSettings> => {
  const { data } = await api.put<SlackSettings>('/config/slack', payload);
  return data;
};

export const sendTestSlack = async (toEmail: string): Promise<{ ok: boolean; error: string | null }> => {
  const { data } = await api.post<{ ok: boolean; error: string | null }>('/config/slack/test', { toEmail });
  return data;
};

// ----- Configuration: Skill options -----
export const getSkillOptions = async (includeInactive = false): Promise<SkillOption[]> => {
  const { data } = await api.get<SkillOption[]>('/config/skills', { params: { includeInactive } });
  return data;
};

export const createSkillOption = async (payload: UpsertOptionPayload): Promise<SkillOption> => {
  const { data } = await api.post<SkillOption>('/config/skills', payload);
  return data;
};

export const updateSkillOption = async (id: number, payload: UpsertOptionPayload): Promise<SkillOption> => {
  const { data } = await api.put<SkillOption>(`/config/skills/${id}`, payload);
  return data;
};

export const deleteSkillOption = async (id: number): Promise<void> => {
  await api.delete(`/config/skills/${id}`);
};

// ----- Configuration: Candidate source options -----
export const getSourceOptions = async (includeInactive = false): Promise<CandidateSourceOption[]> => {
  const { data } = await api.get<CandidateSourceOption[]>('/config/sources', { params: { includeInactive } });
  return data;
};

export const createSourceOption = async (payload: UpsertOptionPayload): Promise<CandidateSourceOption> => {
  const { data } = await api.post<CandidateSourceOption>('/config/sources', payload);
  return data;
};

export const updateSourceOption = async (id: number, payload: UpsertOptionPayload): Promise<CandidateSourceOption> => {
  const { data } = await api.put<CandidateSourceOption>(`/config/sources/${id}`, payload);
  return data;
};

/** Returns the delete outcome (like roles, not skills) so the UI can report a soft-disable. */
export const deleteSourceOption = async (id: number): Promise<DeleteRoleResult> => {
  const { data } = await api.delete<DeleteRoleResult>(`/config/sources/${id}`);
  return data;
};

// ----- Configuration: Interview type options -----
export const getInterviewTypeOptions = async (includeInactive = false): Promise<InterviewTypeOption[]> => {
  const { data } = await api.get<InterviewTypeOption[]>('/config/interview-types', { params: { includeInactive } });
  return data;
};

export const createInterviewTypeOption = async (payload: UpsertOptionPayload): Promise<InterviewTypeOption> => {
  const { data } = await api.post<InterviewTypeOption>('/config/interview-types', payload);
  return data;
};

export const updateInterviewTypeOption = async (id: number, payload: UpsertOptionPayload): Promise<InterviewTypeOption> => {
  const { data } = await api.put<InterviewTypeOption>(`/config/interview-types/${id}`, payload);
  return data;
};

export const deleteInterviewTypeOption = async (id: number): Promise<void> => {
  await api.delete(`/config/interview-types/${id}`);
};

// ----- Configuration: Job opening field options (Location / Department / Priority) -----
export const getJobOpeningOptions = async (kind: JobOpeningOptionKind, includeInactive = false): Promise<JobOpeningOption[]> => {
  const { data } = await api.get<JobOpeningOption[]>(`/config/job-opening-options/${kind}`, { params: { includeInactive } });
  return data;
};

export const createJobOpeningOption = async (kind: JobOpeningOptionKind, payload: UpsertOptionPayload): Promise<JobOpeningOption> => {
  const { data } = await api.post<JobOpeningOption>(`/config/job-opening-options/${kind}`, payload);
  return data;
};

export const updateJobOpeningOption = async (kind: JobOpeningOptionKind, id: number, payload: UpsertOptionPayload): Promise<JobOpeningOption> => {
  const { data } = await api.put<JobOpeningOption>(`/config/job-opening-options/${kind}/${id}`, payload);
  return data;
};

export const deleteJobOpeningOption = async (kind: JobOpeningOptionKind, id: number): Promise<void> => {
  await api.delete(`/config/job-opening-options/${kind}/${id}`);
};
/** Active interview type tags for the schedule form (readable by any authorized user). */
export const getActiveInterviewTypes = async (): Promise<InterviewTypeOption[]> => {
  const { data } = await api.get<InterviewTypeOption[]>('/interviews/types');
  return data;
};

/**
 * Fetches a CV file (with auth) as a blob and returns an object URL + content type
 * for in-app preview. Caller must URL.revokeObjectURL(url) on cleanup.
 */
export const previewCvFile = async (
  candidateId: number,
  fileId: number,
  shared = false
): Promise<{ url: string; contentType: string }> => {
  // Tells the audit trail this was opened, not downloaded (#279).
  const res = await api.get(cvPath(candidateId, fileId, shared), { responseType: 'blob', params: { preview: true } });
  const blob = res.data as Blob;
  const contentType = (res.headers['content-type'] as string | undefined) ?? blob.type ?? '';
  return { url: URL.createObjectURL(blob), contentType };
};

/** The text read from a CV: null when it has not been read yet, empty when the file has none (#14). */
export const getCvText = async (candidateId: number, fileId: number): Promise<{ text: string | null }> => {
  const { data } = await api.get<{ text: string | null }>(`${cvPath(candidateId, fileId, false)}/text`);
  return data;
};

// ----- Interviews & evaluations -----
export const getAssignableUsers = async (): Promise<AssignableUser[]> => {
  const { data } = await api.get<AssignableUser[]>('/interviews/assignable-users');
  return data;
};

export const getMyInterviews = async (): Promise<MyInterview[]> => {
  const { data } = await api.get<MyInterview[]>('/interviews/mine');
  return data;
};

export const getMyInterviewHistory = async (params: {
  tab: MyInterviewTab;
  search?: string;
  page?: number;
  pageSize?: number;
}): Promise<MyInterviewHistory> => {
  const { data } = await api.get<MyInterviewHistory>('/interviews/mine/history', { params });
  return data;
};

export const getInterview = async (id: number): Promise<InterviewDetail> => {
  const { data } = await api.get<InterviewDetail>(`/interviews/${id}`);
  return data;
};

/** Prefill for the reschedule form. A narrower read model than getInterview, which 404s a
 *  recruiter who owns the candidate but is not an assigned interviewer. */
export const getInterviewSchedule = async (id: number): Promise<InterviewSchedule> => {
  const { data } = await api.get<InterviewSchedule>(`/interviews/${id}/schedule`);
  return data;
};

/** Moves a booking. The body fully replaces the schedulable fields. */
export const rescheduleInterview = async (
  id: number,
  payload: ReschedulePayload
): Promise<InterviewSchedule> => {
  const { data } = await api.put<InterviewSchedule>(`/interviews/${id}`, payload);
  return data;
};

/** Cancels a booking and returns the candidate to Call for Interview. */
export const cancelInterview = async (
  id: number,
  payload: { reason: string }
): Promise<InterviewSchedule> => {
  const { data } = await api.post<InterviewSchedule>(`/interviews/${id}/cancel`, payload);
  return data;
};

export const saveEvaluation = async (
  interviewId: number,
  payload: UpsertEvaluationPayload
): Promise<InterviewEvaluation> => {
  const { data } = await api.put<InterviewEvaluation>(`/interviews/${interviewId}/evaluation`, payload);
  return data;
};

// ----- Interview scorecards (#165) -----
/** Every submitted scorecard of an interview the caller may read. 404 when there is none for them. */
export const getScorecards = async (interviewId: number): Promise<Scorecard[]> => {
  const { data } = await api.get<Scorecard[]>(`/interviews/${interviewId}/scorecards`);
  return data;
};

/** What the ratings would score on the current rubric. Saves nothing. */
export const previewScorecard = async (interviewId: number, items: EvaluationItem[]): Promise<ScorecardScore> => {
  const { data } = await api.post<ScorecardScore>(`/interviews/${interviewId}/scorecard/preview`, { items });
  return data;
};

// ----- Notifications -----
export const getNotifications = async (): Promise<NotificationList> => {
  const { data } = await api.get<NotificationList>('/notifications');
  return data;
};

export const markNotificationRead = async (id: number): Promise<void> => {
  await api.post(`/notifications/${id}/read`);
};

export const markAllNotificationsRead = async (): Promise<void> => {
  await api.post('/notifications/read-all');
};

// ----- Offers & Compensation -----
export const getCandidateOffers = async (candidateId: number): Promise<Offer[]> => {
  const { data } = await api.get<Offer[]>(`/candidates/${candidateId}/offers`);
  return data;
};

export const getOfferById = async (candidateId: number, offerId: number): Promise<Offer> => {
  const { data } = await api.get<Offer>(`/candidates/${candidateId}/offers/${offerId}`);
  return data;
};

export const createOffer = async (
  candidateId: number,
  payload: CreateOfferPayload
): Promise<Offer> => {
  const { data } = await api.post<Offer>(`/candidates/${candidateId}/offers`, payload);
  return data;
};

export const updateOffer = async (
  candidateId: number,
  offerId: number,
  payload: UpdateOfferPayload
): Promise<Offer> => {
  const { data } = await api.put<Offer>(`/candidates/${candidateId}/offers/${offerId}`, payload);
  return data;
};

export const submitOfferForApproval = async (
  candidateId: number,
  offerId: number,
  approverUserIds?: number[]
): Promise<Offer> => {
  const { data } = await api.post<Offer>(
    `/candidates/${candidateId}/offers/${offerId}/submit-approval`,
    approverUserIds ?? []
  );
  return data;
};

export const reviewOfferApproval = async (
  candidateId: number,
  offerId: number,
  payload: ReviewOfferApprovalPayload
): Promise<Offer> => {
  const { data } = await api.post<Offer>(
    `/candidates/${candidateId}/offers/${offerId}/review`,
    payload
  );
  return data;
};

export const extendOffer = async (candidateId: number, offerId: number): Promise<Offer> => {
  const { data } = await api.post<Offer>(`/candidates/${candidateId}/offers/${offerId}/extend`);
  return data;
};

export const recordOfferDecision = async (
  candidateId: number,
  offerId: number,
  payload: OfferDecisionPayload
): Promise<Offer> => {
  const { data } = await api.post<Offer>(
    `/candidates/${candidateId}/offers/${offerId}/decision`,
    payload
  );
  return data;
};

export const downloadOfferPdf = async (candidateId: number, offerId: number): Promise<Blob> => {
  const res = await api.get(`/candidates/${candidateId}/offers/${offerId}/pdf`, {
    responseType: 'blob',
  });
  return res.data as Blob;
};

export const getOfferMetrics = async (): Promise<OfferMetrics> => {
  const { data } = await api.get<OfferMetrics>('/offers/metrics');
  return data;
};

// ----- Evaluation Rubrics -----
export const getEvaluationRubrics = async (): Promise<EvaluationRubric[]> => {
  const { data } = await api.get<EvaluationRubric[]>('/evaluation-rubrics');
  return data;
};

export const getEvaluationRubric = async (id: number): Promise<EvaluationRubric> => {
  const { data } = await api.get<EvaluationRubric>(`/evaluation-rubrics/${id}`);
  return data;
};

export const getInterviewEvaluationRubric = async (interviewId: number): Promise<EvaluationRubric> => {
  const { data } = await api.get<EvaluationRubric>(`/evaluation-rubrics/for-interview/${interviewId}`);
  return data;
};

export const createEvaluationRubric = async (
  payload: UpsertEvaluationRubricPayload
): Promise<EvaluationRubric> => {
  const { data } = await api.post<EvaluationRubric>('/evaluation-rubrics', payload);
  return data;
};

export const updateEvaluationRubric = async (
  id: number,
  payload: UpsertEvaluationRubricPayload
): Promise<EvaluationRubric> => {
  const { data } = await api.put<EvaluationRubric>(`/evaluation-rubrics/${id}`, payload);
  return data;
};

export const deleteEvaluationRubric = async (id: number): Promise<void> => {
  await api.delete(`/evaluation-rubrics/${id}`);
};

export const cloneEvaluationRubric = async (id: number): Promise<EvaluationRubric> => {
  const { data } = await api.post<EvaluationRubric>(`/evaluation-rubrics/${id}/clone`);
  return data;
};

export const setDefaultEvaluationRubric = async (id: number): Promise<void> => {
  await api.post(`/evaluation-rubrics/${id}/default`);
};

// ----- Recruiting Operational Analytics -----
export const getRecruitingAnalytics = async (
  params?: AnalyticsFilterParams
): Promise<RecruitingAnalyticsSummary> => {
  const { data } = await api.get<RecruitingAnalyticsSummary>('/analytics', { params });
  return data;
};

// ----- User guide -----
export const getUserGuide = async (): Promise<UserGuide> => {
  const { data } = await api.get<UserGuide>('/user-guide');
  return data;
};

// ----- Sharing evaluations (#182) -----
export const getEvaluationShares = async (candidateId: number): Promise<EvaluationShare[]> => {
  const { data } = await api.get<EvaluationShare[]>(`/candidates/${candidateId}/evaluation-shares`);
  return data;
};

export const getEvaluationShareOptions = async (candidateId: number): Promise<ShareOptions> => {
  const { data } = await api.get<ShareOptions>(`/candidates/${candidateId}/evaluation-shares/options`);
  return data;
};

export const createEvaluationShares = async (
  candidateId: number,
  payload: CreateEvaluationSharesPayload
): Promise<CreateEvaluationSharesResult> => {
  const { data } = await api.post<CreateEvaluationSharesResult>(
    `/candidates/${candidateId}/evaluation-shares`,
    payload
  );
  return data;
};

export const revokeEvaluationShare = async (candidateId: number, shareId: number): Promise<void> => {
  await api.delete(`/candidates/${candidateId}/evaluation-shares/${shareId}`);
};

// ----- Shared with me (#186) -----
export const getSharedWithMe = async (): Promise<SharedEvaluationSummary[]> => {
  const { data } = await api.get<SharedEvaluationSummary[]>('/shared-evaluations/mine');
  return data;
};

export const getSharedReport = async (candidateId: number): Promise<CandidateEvaluationReport> => {
  const { data } = await api.get<CandidateEvaluationReport>(`/shared-evaluations/candidates/${candidateId}`);
  return data;
};

/** The read-only candidate snapshot (no status history) behind a grant. */
export const getSharedProfile = async (candidateId: number): Promise<CandidateDetail> => {
  const { data } = await api.get<CandidateDetail>(`/shared-evaluations/candidates/${candidateId}/profile`);
  return data;
};
