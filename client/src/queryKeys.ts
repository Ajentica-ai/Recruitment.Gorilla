/**
 * Every React Query key in the app (#288). A key written out by hand at each call site drifts: offers used to refresh
 * `['dashboard-kpis']`, which nothing reads, so the dashboard stayed out of date without any error.
 *
 * Invalidating a key also covers every longer key that starts with it, so `all` refreshes a whole group.
 */
export const queryKeys = {
  // Candidates
  candidates: {
    all: ['candidates'],
    list: (filters: object) => ['candidates', filters],
    detail: (id: number) => ['candidate', id],
    emails: (id: number) => ['candidate-emails', id],
    offers: (id: number) => ['candidate-offers', id],
    cvText: (id: number, fileId: number) => ['cv-text', id, fileId],
    batches: ['candidate-batches'],
    /** Every opening a candidate may be filed under, closed ones included. */
    filterRoles: ['candidate-filter-roles'],
    emailOptions: ['candidate-email-options'],
  },
  drafts: {
    /** The lists and counts. An open draft is `detail`. */
    all: ['candidate-drafts'],
    list: (status: string, batch: string, role: string, search: string) => ['candidate-drafts', 'list', status, batch, role, search],
    pendingCount: ['candidate-drafts', 'pending-count'],
    detail: (id: number | null) => ['candidate-draft', id],
    batches: ['draft-batches'],
    experienceEstimate: (id: number | null, roles: unknown) => ['draft-experience-estimate', id, roles],
  },

  // Interviews and evaluations
  interviews: {
    detail: (id: number) => ['interview', id],
    schedule: (id: number) => ['interview-schedule', id],
    /** The rubric each interview uses. */
    rubrics: ['interview-rubric'],
    rubric: (id: number) => ['interview-rubric', id],
    scorecards: (id: number) => ['scorecards', id],
    scorecardPreview: (id: number, items: unknown) => ['scorecard-preview', id, items],
    mine: ['my-interviews'],
    myHistory: ['my-interview-history'],
    myHistoryPage: (filters: object) => ['my-interview-history', filters],
    assignableUsers: ['assignable-users'],
  },
  evaluations: {
    /** The report of every candidate. */
    reports: ['evaluation-report'],
    report: (candidateId: number) => ['evaluation-report', candidateId],
    shares: (candidateId: number) => ['evaluation-shares', candidateId],
    shareOptions: (candidateId: number) => ['evaluation-share-options', candidateId],
    sharedWithMe: ['shared-evaluations', 'mine'],
    sharedReport: (candidateId: number) => ['shared-evaluations', 'report', candidateId],
    sharedProfile: (candidateId: number) => ['shared-evaluations', 'profile', candidateId],
    rubrics: ['evaluation-rubrics'],
  },

  // Dashboard and reporting
  dashboard: {
    all: ['dashboard'],
    kpis: ['dashboard', 'kpis'],
    statusBreakdown: ['dashboard', 'status-breakdown'],
    trend: (days: number) => ['dashboard', 'trend', days],
    trendSummary: (days: number) => ['dashboard', 'trend-summary', days],
    jobOpenings: ['dashboard', 'job-openings'],
    scoped: (roleId: number | null | undefined) => ['dashboard', 'scoped', roleId ?? 'all'],
    offerMetrics: ['dashboard', 'offer-metrics'],
  },
  analytics: {
    all: ['analytics'],
    summary: (filters: object) => ['analytics', 'summary', filters],
  },
  /** The Jobs page. */
  jobs: ['pipeline-jobs'],
  audit: (filters: unknown, page: number) => ['audit', filters, page],

  // Choices offered in forms and filters
  options: {
    statuses: ['status-options'],
    initialStatuses: ['status-options', 'initial'],
    nextStatuses: (candidateId: number) => ['status-options', 'next', candidateId],
    /** Openings that accept candidates now. */
    roles: ['role-options', 'active'],
    skills: ['skill-options', 'active'],
    sources: ['source-options', 'active'],
    interviewTypes: ['interview-types', 'active'],
    recruiters: ['recruiter-options'],
  },
  referrers: {
    directory: ['referrer-directory'],
    detail: (employeeId: string | null | undefined) => ['referrer', employeeId],
    search: (query: string) => ['referrer-search', query],
  },

  // Configuration
  config: {
    all: ['config'],
    jobOpenings: ['config', 'roles', 'all'],
    /** An admin-managed list with its inactive entries, such as `skills`. */
    list: (name: string) => ['config', name, 'all'],
    activeList: (name: string) => ['config', name, 'active'],
    candidateEmails: ['config', 'candidate-emails'],
    email: ['config', 'email'],
    emailOutbox: ['config', 'email-outbox'],
    emailOutboxPage: (status: string, page: number) => ['config', 'email-outbox', status, page],
    hrDirectory: ['config', 'hr-directory'],
    slack: ['config', 'slack'],
  },

  maintenance: ['maintenance'],
  notifications: ['notifications'],
  users: ['users'],
  userGuide: ['user-guide'],
} as const;
