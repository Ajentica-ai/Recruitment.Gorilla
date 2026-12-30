import { lazy, Suspense } from 'react';
import { BrowserRouter, Routes, Route, Navigate, useLocation } from 'react-router-dom';
import { AuthProvider, useAuth } from './auth/AuthContext';
import LoadingPanel from './components/common/Loading';
import RequireRole from './components/RequireRole';
import LoginPage from './pages/LoginPage';
import DashboardPage from './pages/DashboardPage';
import SharedEvaluationsPage from './pages/SharedEvaluationsPage';
import AnalyticsPage from './pages/AnalyticsPage';
import JobsPage from './pages/JobsPage';
import UploadPage from './pages/UploadPage';
import CandidatesPage from './pages/CandidatesPage';
import CandidateDetailPage from './pages/CandidateDetailPage';
import CandidateEvaluationReportPage from './pages/CandidateEvaluationReportPage';
import ConfigurationPage from './pages/ConfigurationPage';
import UsersPage from './pages/UsersPage';
import AuditLogPage from './pages/AuditLogPage';
import ChangePasswordPage from './pages/ChangePasswordPage';
import UserGuidePage from './pages/UserGuidePage';
import InterviewPage from './pages/InterviewPage';
import ScorecardPage from './pages/ScorecardPage';
import MyInterviewsPage from './pages/MyInterviewsPage';
import NotFoundPage from './pages/NotFoundPage';
import AppShell from './components/shell/AppShell';

// Dev-only RG-260 spike. The dynamic import sits behind import.meta.env.DEV, so production builds drop the
// page and its heavy pdf.js / mammoth / Tesseract.js chunks entirely.
const CvOcrSpikePage = import.meta.env.DEV ? lazy(() => import('./pages/CvOcrSpikePage')) : null;

/**
 * Auth gate for everything behind the login page. The chrome itself lives in
 * AppShell; this only decides whether the user gets to see it.
 */
export function ProtectedLayout() {
  const { isAuthenticated, loading, mustChangePassword, loggedOut, expired } = useAuth();
  const location = useLocation();

  if (loading) {
    return <LoadingPanel label="Loading…" />;
  }

  if (!isAuthenticated) {
    // An expired session remembers the page so the same person lands back on it. A deliberate
    // logout does not: the next person to sign in is not necessarily the one who left.
    const from = location.pathname + location.search + location.hash;
    return <Navigate to="/login" replace state={loggedOut ? null : { from, expired }} />;
  }

  // First-login (or post-reset) users are confined to the change-password page
  // until they set a new password.
  if (mustChangePassword && location.pathname !== '/change-password') {
    return <Navigate to="/change-password" replace />;
  }

  return <AppShell />;
}

export default function App() {
  return (
    <BrowserRouter basename={import.meta.env.BASE_URL}>
      <AuthProvider>
        <Routes>
          <Route path="/login" element={<LoginPage />} />
          <Route element={<ProtectedLayout />}>
            <Route path="/" element={<DashboardPage />} />
            <Route
              path="/analytics"
              element={
                <RequireRole roles={['SuperAdmin', 'Admin', 'Recruiter']}>
                  <AnalyticsPage />
                </RequireRole>
              }
            />
            <Route
              path="/jobs"
              element={
                <RequireRole roles={['SuperAdmin', 'Admin', 'Recruiter']}>
                  <JobsPage />
                </RequireRole>
              }
            />
            <Route
              path="/upload"
              element={
                <RequireRole roles={['SuperAdmin', 'Admin', 'Recruiter']}>
                  <UploadPage />
                </RequireRole>
              }
            />
            <Route
              path="/candidates"
              element={
                <RequireRole roles={['SuperAdmin', 'Admin', 'Recruiter']}>
                  <CandidatesPage />
                </RequireRole>
              }
            />
            <Route
              path="/candidates/:id"
              element={
                <RequireRole roles={['SuperAdmin', 'Admin', 'Recruiter']}>
                  <CandidateDetailPage />
                </RequireRole>
              }
            />
            <Route
              path="/candidates/:id/evaluations"
              element={
                <RequireRole roles={['SuperAdmin', 'Admin', 'Recruiter']}>
                  <CandidateEvaluationReportPage />
                </RequireRole>
              }
            />
            <Route path="/interviews/:id" element={<InterviewPage />} />
            {/* No role gate, like the interview itself: the API answers 404 to anyone who may not read it. */}
            <Route path="/interviews/:id/scorecard" element={<ScorecardPage />} />
            {/* Every role: it only ever shows the signed-in user's own assignments. */}
            <Route path="/my-interviews" element={<MyInterviewsPage />} />
            {/* Any signed-in role: access comes from an active grant the server checks, not a role. */}
            <Route path="/shared/candidates/:id/evaluations" element={<SharedEvaluationsPage />} />
            <Route
              path="/configuration"
              element={
                <RequireRole roles={['SuperAdmin', 'Admin']}>
                  <ConfigurationPage />
                </RequireRole>
              }
            />
            <Route
              path="/audit"
              element={
                <RequireRole roles={['SuperAdmin', 'Admin']}>
                  <AuditLogPage />
                </RequireRole>
              }
            />
            <Route
              path="/users"
              element={
                <RequireRole roles={['SuperAdmin']}>
                  <UsersPage />
                </RequireRole>
              }
            />
            {CvOcrSpikePage && (
              <Route
                path="/spike/cv-ocr"
                element={
                  <RequireRole roles={['SuperAdmin', 'Admin']}>
                    <Suspense fallback={<LoadingPanel />}>
                      <CvOcrSpikePage />
                    </Suspense>
                  </RequireRole>
                }
              />
            )}
            <Route path="/change-password" element={<ChangePasswordPage />} />
            <Route path="/user-guide" element={<UserGuidePage />} />
            {/* Last: any path none of the above matched. Still a child of ProtectedLayout, so a
                signed-out visitor is redirected to /login first instead of seeing this (#237). */}
            <Route path="*" element={<NotFoundPage />} />
          </Route>
        </Routes>
      </AuthProvider>
    </BrowserRouter>
  );
}
