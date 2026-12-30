import { useEffect, useState } from 'react';
import { Navigate, useLocation, useNavigate } from 'react-router-dom';
import { isAxiosError } from 'axios';

import BrandLogo from '@/components/BrandLogo';
import ThemeMenu from '@/components/ThemeMenu';
import PasswordInput from '@/components/common/PasswordInput';
import { Alert } from '@/components/ui/alert';
import { Button } from '@/components/ui/button';
import { Field, FieldStack } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { Spinner } from '@/components/ui/spinner';
import { useAuth } from '@/auth/AuthContext';

const INACTIVE_MESSAGE = 'Your account is inactive. Please contact your administrator.';

/** "45 seconds", "4 min 5 s": how long until another attempt is allowed. */
const waitText = (seconds: number) =>
  seconds < 60 ? `${seconds} ${seconds === 1 ? 'second' : 'seconds'}` : `${Math.floor(seconds / 60)} min ${seconds % 60} s`;

interface LocationState {
  from?: string;
  /** The session ended while the person was working (#291). */
  expired?: boolean;
}

export default function LoginPage() {
  const { login, isAuthenticated } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const { from = '/', expired = false } = (location.state as LocationState | null) ?? {};

  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  // Seconds left until the server accepts another attempt (#267); 0 when it does.
  const [wait, setWait] = useState(0);
  const waiting = wait > 0;

  useEffect(() => {
    if (!waiting) return;
    // Counted from the clock, because a background tab runs its timers late.
    const until = Date.now() + wait * 1000;
    const timer = setInterval(() => setWait(Math.max(0, Math.ceil((until - Date.now()) / 1000))), 1000);
    return () => clearInterval(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps -- restarts per wait, not per tick
  }, [waiting]);

  if (isAuthenticated) {
    return <Navigate to={from} replace />;
  }

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    setBusy(true);
    try {
      const user = await login({ email: email.trim(), password });
      navigate(user.mustChangePassword ? '/change-password' : from, { replace: true });
    } catch (err) {
      const status = isAxiosError(err) ? err.response?.status : undefined;
      // The server only says "inactive" once the password was correct (see AuthService.CheckLoginAsync).
      if (isAxiosError(err) && status === 403 && err.response?.data?.code === 'account_inactive') {
        setError(INACTIVE_MESSAGE);
      } else if (isAxiosError(err) && status === 429) {
        setWait(Number(err.response?.data?.retryAfterSeconds) || 60);
      } else {
        setError(status === 401 ? 'Invalid email or password.' : 'Unable to sign in. Please try again.');
      }
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="grid min-h-dvh place-items-center content-center bg-background p-6">
      {/* The one card in the app that floats on an otherwise empty page, so it
          takes dialog-level elevation rather than the resting card shadow. */}
      <div className="relative w-full max-w-[26rem] rounded-[var(--radius-2xl)] border border-border bg-card px-8 py-10 shadow-[var(--shadow-lg)]">
        <ThemeMenu className="absolute top-3 right-3" />

        <BrandLogo layout="stacked" size={68} className="mb-6 w-full justify-center" title="Recruitment Gorilla" />
        <h1 className="mb-6 text-center text-[length:var(--text-2xl)] font-bold tracking-[var(--tracking-display)]">
          Sign in
        </h1>

        <form onSubmit={handleSubmit}>
          <FieldStack>
            {expired && !error && !waiting && (
              <Alert variant="info">Your session expired. Sign in again to go back to where you were.</Alert>
            )}
            {error && <Alert variant="danger">{error}</Alert>}
            {waiting && (
              <Alert variant="danger">
                {/* Read out once. The ticking number is for the eye, or a screen reader would announce every second. */}
                <span className="sr-only">Too many attempts. Wait a few minutes, then try again.</span>
                <span aria-hidden="true">Too many attempts. Try again in {waitText(wait)}.</span>
              </Alert>
            )}

            <Field label="Email" required>
              {(field) => (
                <Input
                  {...field}
                  autoFocus
                  type="email"
                  value={email}
                  onChange={(e) => {
                    setEmail(e.target.value);
                    setWait(0); // The wait was for the other email.
                  }}
                  autoComplete="username"
                />
              )}
            </Field>

            <Field label="Password" required>
              {(field) => (
                <PasswordInput
                  {...field}
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  autoComplete="current-password"
                />
              )}
            </Field>

            <Button type="submit" className="w-full" disabled={busy || waiting}>
              {busy ? (
                <>
                  <Spinner />
                  Signing in…
                </>
              ) : (
                'Sign in'
              )}
            </Button>
          </FieldStack>
        </form>
      </div>
    </div>
  );
}
