export interface CandidateEducation {
  id?: number;
  degree: string;
  institution: string;
  graduationYear?: string | null;
  cgpa?: string | null;
}

export interface CandidateExperience {
  id?: number;
  jobTitle: string;
  company: string;
  duration?: string | null;
  description?: string | null;
  /** Inclusive "yyyy-MM". Read from the CV; cleared when the reviewer retypes the dates. */
  startMonth?: string | null;
  /** Inclusive "yyyy-MM". Null with a startMonth means the role is ongoing. */
  endMonth?: string | null;
}

/** One role as the experience estimate sees it: only the dates matter. */
export interface ExperienceEstimateItem {
  duration?: string | null;
  startMonth?: string | null;
  endMonth?: string | null;
}

export interface ExperienceEstimateResult {
  /** One of the Relevant Experience presets, or null when no role has usable dates. */
  relevantExperience: string | null;
}

export interface CVDraft {
  id?: number;
  fullName: string | null;
  email: string | null;
  phone: string | null;
  currentTitle: string | null;
  skills: string | null;
  summary: string | null;
  linkedInUrl: string | null;
  githubUrl: string | null;
  originalFileName: string;
  storedFileName: string;
  fileType: string;
  fileSizeBytes: number;
  batchId?: string;
  batchName?: string;
  location?: string | null;
  leetCodeUrl?: string | null;
  codeforcesUrl?: string | null;
  hackerRankUrl?: string | null;
  gitLabUrl?: string | null;
  educations?: CandidateEducation[] | null;
  experiences?: CandidateExperience[] | null;
  /** True when the file was a scan and its fields were read from browser OCR text. */
  readFromScan?: boolean;
}

/** What POST /candidate-import returns: the Pending draft an entry became, and what to check in review. */
export interface ImportCandidateResult {
  draft: CVDraft;
  warnings: string[];
}

export interface CandidateDraft {
  id: number;
  fullName: string | null;
  email: string | null;
  phone: string | null;
  currentTitle: string | null;
  relevantExperience: string | null;
  skills: string | null;
  summary: string | null;
  linkedInUrl: string | null;
  githubUrl: string | null;
  portfolioUrl: string | null;
  roleAppliedOptionId: number | null;
  roleAppliedOptionName: string | null;
  sourceOptionId: number | null;
  sourceOptionName: string | null;
  sourceDetail: string | null;
  originalFileName: string;
  storedFileName: string;
  fileType: string;
  fileSizeBytes: number;
  status: 'Pending' | 'Approved' | 'Discarded' | string;
  batchId: string | null;
  batchName: string | null;
  uploadedByUserId: number | null;
  uploadedByUserName: string | null;
  createdAt: string;
  updatedAt: string;
  location?: string | null;
  leetCodeUrl?: string | null;
  codeforcesUrl?: string | null;
  hackerRankUrl?: string | null;
  gitLabUrl?: string | null;
  educations?: CandidateEducation[] | null;
  experiences?: CandidateExperience[] | null;
  /** True when the file was a scan and its fields were read from browser OCR text. */
  readFromScan?: boolean;
}

export interface CandidateDraftListItem {
  id: number;
  fullName: string | null;
  email: string | null;
  phone: string | null;
  currentTitle: string | null;
  relevantExperience: string | null;
  skills: string | null;
  roleAppliedOptionId: number | null;
  roleAppliedOptionName: string | null;
  originalFileName: string;
  storedFileName: string;
  fileType: string;
  fileSizeBytes: number;
  status: 'Pending' | 'Approved' | 'Discarded' | string;
  batchId: string | null;
  batchName: string | null;
  createdAt: string;
  location?: string | null;
}

export interface UpdateCandidateDraftRequest {
  fullName?: string | null;
  email?: string | null;
  phone?: string | null;
  currentTitle?: string | null;
  relevantExperience?: string | null;
  skills?: string | null;
  summary?: string | null;
  linkedInUrl?: string | null;
  githubUrl?: string | null;
  portfolioUrl?: string | null;
  roleAppliedOptionId?: number | null;
  sourceOptionId?: number | null;
  sourceDetail?: string | null;
  location?: string | null;
  leetCodeUrl?: string | null;
  codeforcesUrl?: string | null;
  hackerRankUrl?: string | null;
  gitLabUrl?: string | null;
  educations?: CandidateEducation[] | null;
  experiences?: CandidateExperience[] | null;
}

export interface ApproveCandidateDraftRequest {
  fullName: string;
  email: string;
  phone?: string | null;
  currentTitle?: string | null;
  relevantExperience?: string;
  skills?: string | null;
  summary?: string | null;
  linkedInUrl?: string | null;
  githubUrl?: string | null;
  portfolioUrl?: string | null;
  roleAppliedOptionId: number;
  sourceOptionId?: number | null;
  sourceDetail?: string | null;
  skillOptionIds?: number[];
  isReferred?: boolean;
  referenceName?: string | null;
  referenceEmail?: string | null;
  referenceEmployeeId?: string | null;
  location?: string | null;
  leetCodeUrl?: string | null;
  codeforcesUrl?: string | null;
  hackerRankUrl?: string | null;
  gitLabUrl?: string | null;
  educations?: CandidateEducation[] | null;
  experiences?: CandidateExperience[] | null;
  /** The reviewer saw that a candidate with this email exists and wants this one too (#269). */
  allowDuplicate?: boolean;
}

/** A draft a bulk approval left out, and why. `name` is null when the caller may not see it. */
export interface SkippedDraft {
  draftId: number;
  name: string | null;
  reason: string;
}

export interface BulkApproveDraftsRequest {
  draftIds: number[];
  defaultRoleAppliedOptionId?: number;
  defaultSourceOptionId?: number;
  defaultRelevantExperience?: string;
}

export interface BulkDiscardDraftsRequest {
  draftIds: number[];
}

export interface DraftBatchSummary {
  batchId: string;
  batchName: string;
  totalDrafts: number;
  pendingDrafts: number;
  approvedDrafts: number;
  discardedDrafts: number;
  createdAt: string;
}

export interface DraftsFilterParams {
  status?: string;
  batchId?: string;
  roleId?: number;
  search?: string;
  page?: number;
  pageSize?: number;
  cursor?: number;
}

export interface PagedDraftsResult {
  items: CandidateDraftListItem[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
  totalPending: number;
  totalApproved: number;
  totalDiscarded: number;
  nextCursor: number | null;
}

export interface CreateCandidatePayload {
  fullName: string;
  email: string;
  phone: string | null;
  currentTitle: string | null;
  relevantExperience: string;
  skills: string | null;
  summary: string | null;
  linkedInUrl: string | null;
  githubUrl: string | null;
  portfolioUrl: string | null;
  appliedRole: string | null;
  isReferred: boolean;
  referenceName: string | null;
  referenceEmail: string | null;
  referenceEmployeeId: string | null;
  roleAppliedOptionId: number | null;
  skillOptionIds: number[];
  storedFileName: string;
  originalFileName: string;
  fileType: string;
  fileSizeBytes: number;
  initialStatus: string;
  initialStatusComment: string | null;
  allowDuplicate?: boolean;
  sourceOptionId: number | null;
  sourceDetail: string | null;
  location?: string | null;
  leetCodeUrl?: string | null;
  codeforcesUrl?: string | null;
  hackerRankUrl?: string | null;
  gitLabUrl?: string | null;
  educations?: CandidateEducation[] | null;
  experiences?: CandidateExperience[] | null;
}

export interface DuplicateCandidate {
  message: string;
  // Null when the duplicate exists outside the caller's own access scope: a duplicate was
  // found, but which candidate it is isn't disclosed.
  existing: CandidateListItem | null;
}

export interface UpdateCandidatePayload {
  fullName: string;
  email: string;
  phone: string | null;
  currentTitle: string | null;
  relevantExperience: string;
  skills: string | null;
  summary: string | null;
  linkedInUrl: string | null;
  githubUrl: string | null;
  portfolioUrl: string | null;
  appliedRole: string | null;
  isReferred: boolean;
  referenceName: string | null;
  referenceEmail: string | null;
  referenceEmployeeId: string | null;
  roleAppliedOptionId: number | null;
  skillOptionIds: number[];
  sourceOptionId?: number | null;
  sourceDetail?: string | null;
  location?: string | null;
  leetCodeUrl?: string | null;
  codeforcesUrl?: string | null;
  hackerRankUrl?: string | null;
  gitLabUrl?: string | null;
  educations?: CandidateEducation[] | null;
  experiences?: CandidateExperience[] | null;
}

export interface CandidateSourceOption {
  id: number;
  name: string;
  sortOrder: number;
  isActive: boolean;
}

export interface RoleAppliedOption {
  id: number;
  name: string;
  sortOrder: number;
  isActive: boolean;
  // Job-opening posting metadata
  location?: string | null;
  department?: string | null;
  priority?: string | null;
  createdAt: string;   // = posted date (read-only)
  endDate: string;     // required closing deadline
  title: string;       // computed: "{name} — {posted date}"
  recruiters: { userId: number; name: string }[];
  evaluationRubricId?: number | null;
  evaluationRubricName?: string | null;
  candidateCount?: number;
}

export interface SkillOption {
  id: number;
  name: string;
  sortOrder: number;
  isActive: boolean;
}

/** Which job-opening field a value list belongs to; also the API route segment. */
export type JobOpeningOptionKind = 'location' | 'department' | 'priority';

export interface JobOpeningOption {
  id: number;
  kind: string;
  name: string;
  sortOrder: number;
  isActive: boolean;
}

export interface InterviewTypeOption {
  id: number;
  name: string;
  sortOrder: number;
  isActive: boolean;
}

export interface UpsertOptionPayload {
  name: string;
  sortOrder: number;
  isActive: boolean;
  // Job-opening fields — only sent for role options (skills ignore them).
  location?: string | null;
  department?: string | null;
  priority?: string | null;
  endDate?: string | null;   // required for roles
  recruiterUserIds?: number[];
  evaluationRubricId?: number | null;
}

export interface DeleteRoleResult {
  deleted: boolean;
  deactivated: boolean;
  candidateCount: number;
}

export interface StatusChangePayload {
  status: string;
  comment: string | null;
  taskDetails: string | null;
  submissionUrl: string | null;
  interviewAt: string | null;
  // Required (non-empty) when status === 'Interview Scheduled'.
  interviewerUserIds?: number[] | null;
  // Optional when status === 'Interview Scheduled': interview type tag ids.
  interviewTypeOptionIds?: number[] | null;
  // Optional when status === 'Interview Scheduled': sets the calendar invite's end time.
  interviewDurationMinutes?: number | null;
  // Optional when status === 'Interview Scheduled' (#187): share earlier rounds' evaluations with the panel.
  shareEarlierRoundsWithPanel?: boolean;
  // The recruiter ticked "Email the candidate" (#15). Left out means no email.
  emailCandidate?: boolean;
}

export interface CandidateListItem {
  id: number;
  fullName: string;
  email: string;
  phone: string | null;
  currentTitle: string | null;
  appliedRole: string | null;
  currentStatus: string;
  createdAt: string;
  source: string | null;
  updatedAt?: string;
  batchName?: string | null;
}

export interface CVFileInfo {
  id: number;
  originalFileName: string;
  fileType: string;
  fileSizeBytes: number;
  uploadedAt: string;
}

export interface StatusHistoryEntry {
  id: number;
  status: string;
  comment: string | null;
  taskDetails: string | null;
  submissionUrl: string | null;
  interviewAt: string | null;
  changedAt: string;
  changedBy: string;
  interviewId: number | null;
  interviewers: { userId: number; name: string }[];
  interviewTags: string[];
  evaluationSummaries: EvaluationSummary[];
  /** Where the booking stands now, after any reschedule. `interviewAt` above stays the
   *  honest record of what was first booked, so the timeline headline reads this one. */
  interviewScheduledAt: string | null;
  interviewStatus: InterviewLifecycleStatus | null;
  interviewEvents: InterviewEventEntry[] | null;
}

export interface EvaluationSummary {
  interviewerName: string;
  overallRating: number | null;
  recommendation: string | null;
  recommendationOther: string | null;
  submittedAt: string | null;
}

export interface StatusOption {
  id: number;
  name: string;
  sortOrder: number;
  isInitial: boolean;
}

export interface CandidateDetail {
  id: number;
  fullName: string;
  email: string;
  phone: string | null;
  currentTitle: string | null;
  relevantExperience: string;
  skills: string | null;
  summary: string | null;
  linkedInUrl: string | null;
  githubUrl: string | null;
  portfolioUrl: string | null;
  appliedRole: string | null;
  isReferred: boolean;
  referenceName: string | null;
  referenceEmail: string | null;
  referenceEmployeeId: string | null;
  /** Set by the server: Directory, DirectoryUnverified or Manual. Null on older rows (#157). */
  referenceSource?: string | null;
  roleAppliedOptionId: number | null;
  roleApplied: string | null;
  skillOptions: SkillOption[];
  currentStatus: string;
  createdAt: string;
  updatedAt: string;
  cvFiles: CVFileInfo[];
  statusHistory: StatusHistoryEntry[];
  roleEndDate: string | null;
  roleClosed: boolean;
  sourceOptionId: number | null;
  source: string | null;
  sourceDetail: string | null;
  location?: string | null;
  leetCodeUrl?: string | null;
  codeforcesUrl?: string | null;
  hackerRankUrl?: string | null;
  gitLabUrl?: string | null;
  educations?: CandidateEducation[] | null;
  experiences?: CandidateExperience[] | null;
}

export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface AuditLogEntry {
  id: number;
  timestamp: string;
  actorUserId: number | null;
  actorName: string;
  action: string;
  entityType: string | null;
  entityId: number | null;
  summary: string | null;
  details: string | null;
}

export interface AuditQuery {
  entityType?: string;
  action?: string;
  from?: string;
  to?: string;
  page?: number;
  pageSize?: number;
}

export type Role = 'SuperAdmin' | 'Admin' | 'Recruiter' | 'Interviewer';

export const ALL_ROLES: Role[] = ['SuperAdmin', 'Admin', 'Recruiter', 'Interviewer'];

export interface UserGuideChapter {
  id: string;
  title: string;
  markdown: string;
}

/** The user guide cut to the caller's edition — see `GET /api/user-guide`. */
export interface UserGuide {
  edition: string;
  label: string;
  chapters: UserGuideChapter[];
}

export interface LoginPayload {
  email: string;
  password: string;
}

export interface LoginResult {
  token: string;
  userId: number;
  name: string;
  email: string;
  roles: Role[];
  mustChangePassword: boolean;
  expiresAt: string;
}

export interface AuthUser {
  id: number;
  name: string;
  email: string;
  roles: Role[];
  mustChangePassword: boolean;
}

export interface ChangePasswordPayload {
  currentPassword: string;
  newPassword: string;
}

export interface UserListItem {
  id: number;
  name: string;
  email: string;
  roles: Role[];
  isActive: boolean;
  mustChangePassword: boolean;
  createdAt: string;
  lastLoginAt: string | null;
}

export interface CreateUserPayload {
  name: string;
  email: string;
  roles: Role[];
  temporaryPassword: string;
}

export interface UpdateUserPayload {
  name: string;
  roles: Role[];
  isActive: boolean;
}

export interface ResetPasswordPayload {
  temporaryPassword: string;
}

// ----- Dashboard -----
export interface DashboardKpis {
  totalCandidates: number;
  inProcess: number;
  recommended: number;
  rejected: number;
  newThisWeek: number;
  referredCount: number;
  referredPercent: number;
  /** Created in the 7 days before `newThisWeek`'s window. */
  newPrevWeek: number;
  /** Now in the positive bucket and first entered it in the last 7 days. */
  recommendedThisWeek: number;
  /** Now in the negative bucket and first entered it in the last 7 days. */
  rejectedThisWeek: number;
}

/** Totals behind the applications trend: its own window and the equally long one before it. */
export interface ApplicationsSummary {
  days: number;
  total: number;
  previousTotal: number;
}

export interface StatusCount {
  status: string;
  count: number;
  sortOrder: number;
}

export interface NameCount {
  name: string;
  count: number;
}

export interface TrendPoint {
  date: string;
  count: number;
}

export interface UpcomingInterview {
  candidateId: number;
  fullName: string;
  role: string | null;
  currentStatus: string;
  interviewAt: string;
}

export interface ActivityItem {
  candidateId: number;
  fullName: string;
  status: string;
  changedBy: string;
  changedAt: string;
}

export interface JobOpening {
  id: number;
  title: string;
  location: string | null;
  department: string | null;
  priority: string | null;
  postedDate: string;
  endDate: string;
  applicants: number;
}

/** Owner-scoped remainder (candidate-centric). Org-wide figures come from their own endpoints. */
export interface DashboardData {
  byRole: NameCount[];
  topSkills: NameCount[];
  upcomingInterviews: UpcomingInterview[];
  recentActivity: ActivityItem[];
}

// ----- Interviews & evaluations -----
export interface AssignableUser {
  id: number;
  name: string;
  email: string;
}

export type EvaluationState = 'None' | 'Draft' | 'Submitted';

export type MyInterviewTab = 'upcoming' | 'awaiting' | 'submitted' | 'cancelled';

export interface MyInterviewHistoryRow {
  id: number;
  candidateId: number;
  candidateName: string;
  role: string | null;
  scheduledAt: string;
  status: 'Scheduled' | 'Cancelled';
  evaluationState: EvaluationState;
  /** The user's own submitted recommendation and rating; null until they submit. */
  recommendation: string | null;
  overallRating: number | null;
}

export interface MyInterviewHistory {
  items: MyInterviewHistoryRow[];
  totalCount: number;
  page: number;
  pageSize: number;
  counts: Record<MyInterviewTab, number>;
}

export interface MyInterview {
  id: number;
  candidateId: number;
  candidateName: string;
  role: string | null;
  scheduledAt: string;
  evaluationState: EvaluationState;
}

export interface EvaluationItem {
  criterionKey: string;
  rating: number | null;
  comment: string | null;
}

export interface InterviewEvaluation {
  id: number;
  interviewerUserId: number;
  interviewerName: string;
  generalAssessment: string | null;
  recommendation: string | null;
  recommendationOther: string | null;
  overallRating: number | null;
  isSubmitted: boolean;
  submittedAt: string | null;
  items: EvaluationItem[];
  // One point per line, all optional (#165).
  strengths?: string | null;
  concerns?: string | null;
  redFlags?: string | null;
  nextSteps?: string | null;
  /** The weighted score at submit. Null on drafts and on evaluations from before weighted scoring. */
  score?: number | null;
  band?: string | null;
}

export interface InterviewInterviewerInfo {
  userId: number;
  name: string;
}

export interface InterviewDetail {
  id: number;
  scheduledAt: string;
  candidate: CandidateDetail;
  interviewers: InterviewInterviewerInfo[];
  canEvaluate: boolean;
  myEvaluation: InterviewEvaluation | null;
  allEvaluations: InterviewEvaluation[] | null;
  notes: string | null;
  interviewTags: string[];
  durationMinutes: number;
  status: InterviewLifecycleStatus;
}

// ----- Interview lifecycle: move or cancel a booking (issue #173) -----

export type InterviewLifecycleStatus = 'Scheduled' | 'Cancelled';

export interface InterviewEventEntry {
  eventType: 'Scheduled' | 'Rescheduled' | 'RescheduledBackdated' | 'Cancelled';
  previousScheduledAt: string | null;
  newScheduledAt: string | null;
  reason: string | null;
  actorName: string;
  createdAt: string;
}

/** Prefill for the reschedule form (GET /interviews/{id}/schedule). */
export interface InterviewSchedule {
  id: number;
  candidateId: number;
  candidateName: string;
  status: InterviewLifecycleStatus;
  scheduledAt: string;
  durationMinutes: number;
  notes: string | null;
  interviewerUserIds: number[];
  interviewTypeOptionIds: number[];
  /** True once any interviewer has submitted: the interview happened, so both writes are refused. */
  hasSubmittedEvaluation: boolean;
  events: InterviewEventEntry[];
  /** Earlier rounds are shared with this panel (#187). */
  shareEarlierRoundsWithPanel: boolean;
}

export interface ReschedulePayload {
  scheduledAt: string;
  durationMinutes: number;
  notes: string | null;
  interviewerUserIds: number[];
  interviewTypeOptionIds: number[];
  reason: string | null;
  /** Omit to leave the booking's setting as it is (#187). */
  shareEarlierRoundsWithPanel?: boolean;
}

// ----- Candidate evaluation report (Recruiter+) -----
export interface RecommendationCount {
  recommendation: string;
  count: number;
}

export interface CriterionAverage {
  criterionKey: string;
  average: number;
  count: number;
}

export interface EvaluationReportSummary {
  interviewerCount: number;
  averageOverall: number | null;
  recommendationCounts: RecommendationCount[];
  criterionAverages: CriterionAverage[];
}

export interface ReportEvaluation {
  interviewId: number;
  scheduledAt: string;
  interviewTags: string[];
  evaluation: InterviewEvaluation;
}

/** A criterion the report's ratings were given on (#190). */
export interface ReportCriterion {
  key: string;
  label: string;
  /** The rubric section, or "Other criteria" for a rated key the rubric does not know. */
  section: string;
}

export interface CandidateEvaluationReport {
  candidateId: number;
  fullName: string;
  roleApplied: string | null;
  summary: EvaluationReportSummary;
  evaluations: ReportEvaluation[];
  /** The criteria the ratings were given on. Empty or absent: use the built-in ones. */
  criteria?: ReportCriterion[];
}

export interface UpsertEvaluationPayload {
  generalAssessment: string | null;
  recommendation: string | null;
  recommendationOther: string | null;
  overallRating: number | null;
  items: EvaluationItem[];
  submit: boolean;
  strengths?: string | null;
  concerns?: string | null;
  redFlags?: string | null;
  nextSteps?: string | null;
}

export interface AppNotification {
  id: number;
  title: string;
  message: string;
  linkUrl: string | null;
  isRead: boolean;
  createdAt: string;
}

export interface NotificationList {
  items: AppNotification[];
  unreadCount: number;
}

// ----- Email / SMTP settings (SuperAdmin) -----
export type EmailProvider = 'Smtp' | 'HttpApi';

export interface EmailSettings {
  provider: EmailProvider;
  host: string;
  port: number;
  user: string | null;
  fromAddress: string;
  fromName: string;
  useStartTls: boolean;
  apiBaseUrl: string;
  allowedRecipientDomains: string;
  enabled: boolean;
  passwordSet: boolean;
  apiKeySet: boolean;
  updatedAt: string | null;
}

export interface UpsertEmailSettings {
  provider: EmailProvider;
  host: string;
  port: number;
  user: string | null;
  password: string | null; // write-only; blank keeps the stored password
  fromAddress: string;
  fromName: string;
  useStartTls: boolean;
  apiBaseUrl: string | null;
  apiKey: string | null; // write-only; blank keeps the stored key
  allowedRecipientDomains: string | null;
  enabled: boolean;
}

export interface TestEmailResult {
  ok: boolean;
  error: string | null;
  messageId?: string | null;
}

// ----- Email delivery log (SuperAdmin) -----
export type OutboundEmailStatus = 'Pending' | 'Sending' | 'Sent' | 'Failed' | 'Unknown';

export interface OutboundEmail {
  id: number;
  toEmail: string;
  toName: string;
  subject: string;
  status: OutboundEmailStatus;
  provider: string | null;
  attempts: number;
  lastError: string | null;
  providerMessageId: string | null;
  nextAttemptAt: string;
  createdAt: string;
  sentAt: string | null;
  updatedAt: string;
}

// ----- Employee directory (#157) -----
export interface ReferrerOption {
  employeeId: string;
  fullName: string;
  workEmail: string;
  jobTitle: string | null;
  department: string | null;
  isActive: boolean;
}

/** Always a 200: `available: false` means "use the text fields", not an error. */
export interface ReferrerOptions {
  available: boolean;
  reason: 'not_configured' | 'unavailable' | 'invalid_query' | null;
  items: ReferrerOption[];
  truncated: boolean;
}

/** Maintenance mode: the whole platform is read-only while `enabled`. */
export interface MaintenanceStatus {
  enabled: boolean;
  updatedAt: string | null;
}

export interface HrDirectorySettings {
  enabled: boolean;
  baseUrl: string;
  apiKeySet: boolean;
  configFallback: boolean;
  updatedAt: string | null;
}

// ----- Candidate emails (#15) -----
export interface CandidateEmailTemplate {
  key: string;
  name: string;
  when: string;
  tags: string[];
  subject: string;
  body: string;
  enabled: boolean;
  updatedAt: string;
}

export interface CandidateEmailTemplates {
  templates: CandidateEmailTemplate[];
  deliveryWarning: string | null;
}

/** A template a recruiter can use. `statuses` are the status changes it goes with; StatusUpdate covers the rest. */
export interface CandidateEmailOption {
  key: string;
  name: string;
  enabled: boolean;
  statuses: string[];
}

export interface CandidateEmail {
  id: number;
  templateKey: string | null;
  templateName: string | null;
  toEmail: string;
  subject: string;
  body: string;
  status: OutboundEmailStatus;
  sentByName: string;
  createdAt: string;
  sentAt: string | null;
  canResend: boolean;
}

export interface OutboundEmailQuery {
  status?: OutboundEmailStatus;
  page?: number;
  pageSize?: number;
}

export interface ResendEmailResult {
  ok: boolean;
  error: string | null;
}

// ----- Slack settings (SuperAdmin) -----
export interface SlackCategorySetting {
  key: string;
  label: string;
  slackEnabled: boolean;
}

export interface SlackSettings {
  enabled: boolean;
  botTokenSet: boolean;
  configFallback: boolean;
  updatedAt: string | null;
  categories: SlackCategorySetting[];
}

export interface UpsertSlackSettings {
  botToken: string | null; // write-only; blank keeps the stored token
  enabled: boolean;
  categories: { key: string; slackEnabled: boolean }[];
}

// ----- Offers & Compensation -----
export interface OfferApproval {
  id: number;
  offerId: number;
  approverUserId: number;
  approverName: string;
  approverEmail: string;
  status: 'Pending' | 'Approved' | 'Rejected';
  comment: string | null;
  reviewedAt: string | null;
  createdAt: string;
}

export type OfferStatus =
  | 'Draft'
  | 'PendingApproval'
  | 'Approved'
  | 'Extended'
  | 'Accepted'
  | 'Declined'
  | 'Withdrawn';

export interface Offer {
  id: number;
  candidateId: number;
  candidateName: string;
  candidateEmail: string;
  jobTitle: string;
  baseSalary: number;
  currency: string;
  bonus: number | null;
  equity: string | null;
  /** A calendar day, `YYYY-MM-DD`: no time and no timezone (#283). Show it with `formatCalendarDate`. */
  startDate: string | null;
  /** A calendar day, like `startDate`. */
  expirationDate: string | null;
  notes: string | null;
  status: OfferStatus;
  createdByUserId: number;
  createdByName: string;
  createdAt: string;
  updatedAt: string;
  extendedAt: string | null;
  respondedAt: string | null;
  declineReason: string | null;
  approvals: OfferApproval[];
}

export interface CreateOfferPayload {
  jobTitle?: string;
  baseSalary: number;
  currency?: string;
  bonus?: number | null;
  equity?: string | null;
  startDate?: string | null;
  expirationDate?: string | null;
  notes?: string | null;
}

export interface UpdateOfferPayload extends CreateOfferPayload {}

export interface ReviewOfferApprovalPayload {
  decision: 'Approved' | 'Rejected';
  comment?: string;
}

export interface OfferDecisionPayload {
  decision: 'Accepted' | 'Declined';
  reason?: string;
}

export interface OfferMetrics {
  totalOffers: number;
  activeOffers: number;
  acceptedOffers: number;
  declinedOffers: number;
  totalHired: number;
  acceptanceRatePercentage: number;
}

// ----- Evaluation Rubrics -----
/** A criterion in the flat list the form and the report read. `sectionName` is its domain's name. */
export interface RubricCriterion {
  id: number;
  evaluationRubricId: number;
  sectionName: string;
  key: string;
  label: string;
  hint?: string | null;
  sortOrder: number;
}

/** A weighted group of criteria (#165). `criterionIds` are in display order. */
export interface RubricDomain {
  id: number;
  name: string;
  weight: number;
  sortOrder: number;
  gateMinAverage: number | null;
  gateLabel: string | null;
  criterionIds: number[];
}

export interface RubricBand {
  label: string;
  minScore: number;
  isGateFailureCap: boolean;
}

export interface EvaluationRubric {
  id: number;
  name: string;
  description?: string | null;
  isDefault: boolean;
  isActive: boolean;
  criteriaCount: number;
  assignedRolesCount: number;
  criteria: RubricCriterion[];
  createdAt: string;
  updatedAt: string;
  hiringBar: number;
  strongThreshold: number;
  domains: RubricDomain[];
  bands: RubricBand[];
}

export interface UpsertRubricDomainPayload {
  id: number | null;
  name: string;
  weight: number;
  gateMinAverage: number | null;
  gateLabel: string | null;
  criteria: { id: number | null; key: string; label: string; hint: string | null }[];
}

export interface UpsertEvaluationRubricPayload {
  name: string;
  description?: string | null;
  isDefault: boolean;
  isActive: boolean;
  hiringBar: number;
  strongThreshold: number;
  domains: UpsertRubricDomainPayload[];
}

// ----- Interview scorecard (#165) -----
export interface ScorecardDomain {
  name: string;
  weight: number;
  ratedCount: number;
  criteriaCount: number;
  average: number | null;
  contribution: number | null;
  status: 'BelowBar' | 'MeetsBar' | 'Strong' | null;
  gateMinAverage: number | null;
  gateLabel: string | null;
  gatePassed: boolean | null;
}

export interface ScorecardScore {
  score: number | null;
  band: string | null;
  /** Set only when a failed gate lowered the band. */
  bandBeforeGates: string | null;
  gatesPassed: boolean | null;
  assessedWeight: number;
  totalWeight: number;
  hiringBar: number;
  strongThreshold: number;
  domains: ScorecardDomain[];
  bands: RubricBand[];
}

export interface Scorecard {
  interviewId: number;
  candidateId: number;
  candidateName: string;
  roleApplied: string | null;
  scheduledAt: string;
  rubricName: string | null;
  /** Submitted before weighted scoring: ratings only, no score. */
  isLegacy: boolean;
  result: ScorecardScore | null;
  evaluation: InterviewEvaluation;
}

// ----- Recruiting Operational Analytics -----
export interface AnalyticsFilterParams {
  preset?: string;
  from?: string;
  to?: string;
  roleId?: number;
}

export interface TimeToHireMetrics {
  averageDays: number;
  medianDays: number;
  fastestDays: number;
  longestDays: number;
  totalHires: number;
  changeVsPreviousPeriodPercent: number | null;
}

export interface StageVelocity {
  stageName: string;
  sortOrder: number;
  averageDays: number;
  medianDays: number;
  candidatesCount: number;
}

export interface FunnelStage {
  stageKey: string;
  stageName: string;
  stepNumber: number;
  totalEntered: number;
  conversionFromStartPercent: number;
  conversionFromPreviousPercent: number;
  dropoffCount: number;
}

export interface SourcePerformance {
  sourceId: number | null;
  sourceName: string;
  totalApplicants: number;
  screenedCount: number;
  interviewedCount: number;
  offeredCount: number;
  hiredCount: number;
  conversionToHirePercent: number;
  shareOfTotalHiresPercent: number;
}

export interface RecruiterWorkload {
  recruiterUserId: number;
  recruiterName: string;
  activeCandidates: number;
  totalAssigned: number;
  transitionsLogged: number;
  interviewsParticipated: number;
  hiresMade: number;
}

export interface RecruitingAnalyticsSummary {
  timeToHire: TimeToHireMetrics;
  averagePipelineDays: number;
  overallFunnelConversionRate: number;
  totalCandidatesInPeriod: number;
  activeCandidates: number;
  funnelStages: FunnelStage[];
  stageVelocities: StageVelocity[];
  sourcingChannels: SourcePerformance[];
  recruiterWorkloads: RecruiterWorkload[];
  periodStart: string;
  periodEnd: string;
}



// ----- Sharing evaluations with a named user (#182) -----

export interface EvaluationShare {
  id: number;
  candidateId: number;
  /** Null = every round of the candidate, future ones included. */
  interviewId: number | null;
  interviewScheduledAt: string | null;
  granteeUserId: number;
  granteeName: string;
  granteeEmail: string;
  /** `Manual`, or `PanelAutoShare` for a share made by booking the next round. */
  source: string;
  note: string | null;
  expiresAt: string | null;
  isActive: boolean;
  grantedByUserId: number | null;
  grantedByName: string | null;
  createdAt: string;
  revokedAt: string | null;
  revokedByUserId: number | null;
  revokedByName: string | null;
}

export interface CreateEvaluationSharesPayload {
  granteeUserIds: number[];
  /** Empty or omitted = all rounds. */
  interviewIds?: number[];
  expiresAt?: string | null;
  note?: string | null;
}

export interface SkippedGrantee {
  userId: number;
  name: string;
  reason: string;
}

export interface CreateEvaluationSharesResult {
  shares: EvaluationShare[];
  skipped: SkippedGrantee[];
}

export interface ShareOptionInterview {
  interviewId: number;
  scheduledAt: string;
  status: string;
  tags: string[];
  panel: string[];
}

export interface ShareOptionUser {
  userId: number;
  name: string;
  email: string;
  alreadyHasAccess: boolean;
  reason: string | null;
}

export interface ShareOptions {
  interviews: ShareOptionInterview[];
  users: ShareOptionUser[];
  /** Non-cancelled interviews with a submitted evaluation: the booking forms offer sharing only above zero. */
  earlierRoundsWithEvaluations: number;
}

// ----- Shared with me (#182, #186) -----

export interface SharedInterview {
  interviewId: number;
  scheduledAt: string;
}

/** A candidate shared with the caller, merged across their active grants (`GET api/shared-evaluations/mine`). */
export interface SharedEvaluationSummary {
  candidateId: number;
  candidateName: string;
  roleApplied: string | null;
  /** True when any active grant covers every round, future ones included. */
  allRounds: boolean;
  interviews: SharedInterview[];
  grantedByName: string | null;
  note: string | null;
  /** Null when any active grant never expires. */
  expiresAt: string | null;
  /** What the caller can read now; can be lower than what was shared. */
  visibleEvaluationCount: number;
}
