import { lazy, type ComponentType } from 'react';

/**
 * Every page is its own download (#293), so an interviewer who opens two of them does not wait for the charts, the user guide
 * and the draft review workspace. The login and not-found pages are small and part of the first download.
 */
const loaders = {
  '/': () => import('./DashboardPage'),
  '/analytics': () => import('./AnalyticsPage'),
  '/jobs': () => import('./JobsPage'),
  '/upload': () => import('./UploadPage'),
  '/candidates': () => import('./CandidatesPage'),
  '/candidates/:id': () => import('./CandidateDetailPage'),
  '/candidates/:id/evaluations': () => import('./CandidateEvaluationReportPage'),
  '/interviews/:id': () => import('./InterviewPage'),
  '/interviews/:id/scorecard': () => import('./ScorecardPage'),
  '/my-interviews': () => import('./MyInterviewsPage'),
  '/shared/candidates/:id/evaluations': () => import('./SharedEvaluationsPage'),
  '/configuration': () => import('./ConfigurationPage'),
  '/audit': () => import('./AuditLogPage'),
  '/users': () => import('./UsersPage'),
  '/change-password': () => import('./ChangePasswordPage'),
  '/user-guide': () => import('./UserGuidePage'),
} satisfies Record<string, () => Promise<{ default: ComponentType }>>;

/** Starts downloading a page someone is about to open. A failure shows when they do open it. */
export function preloadPage(path: string): void {
  if (path in loaders) loaders[path as keyof typeof loaders]().catch(() => {});
}

export const DashboardPage = lazy(loaders['/']);
export const AnalyticsPage = lazy(loaders['/analytics']);
export const JobsPage = lazy(loaders['/jobs']);
export const UploadPage = lazy(loaders['/upload']);
export const CandidatesPage = lazy(loaders['/candidates']);
export const CandidateDetailPage = lazy(loaders['/candidates/:id']);
export const CandidateEvaluationReportPage = lazy(loaders['/candidates/:id/evaluations']);
export const InterviewPage = lazy(loaders['/interviews/:id']);
export const ScorecardPage = lazy(loaders['/interviews/:id/scorecard']);
export const MyInterviewsPage = lazy(loaders['/my-interviews']);
export const SharedEvaluationsPage = lazy(loaders['/shared/candidates/:id/evaluations']);
export const ConfigurationPage = lazy(loaders['/configuration']);
export const AuditLogPage = lazy(loaders['/audit']);
export const UsersPage = lazy(loaders['/users']);
export const ChangePasswordPage = lazy(loaders['/change-password']);
export const UserGuidePage = lazy(loaders['/user-guide']);
