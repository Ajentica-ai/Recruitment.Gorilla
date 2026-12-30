import { useEffect, useId } from 'react';
import { useBlocker } from 'react-router-dom';
import { onSessionEnd } from '@/services/session';
import { atRisk, type LeaveWarning } from '@/lib/unsavedWork';
import LeaveQuestion from './LeaveQuestion';

/**
 * Asks before work on this page is lost (#292): when following a link or going back, and when closing or reloading the tab,
 * where the browser shows its own text. Render it next to the form, with `when` true while there is something to lose.
 */
export default function UnsavedChangesGuard({
  when,
  title = 'Leave without saving?',
  message = 'Your changes have not been saved.',
  leaveLabel = 'Leave',
}: { when: boolean } & Partial<LeaveWarning>) {
  const id = useId();
  // Only a change of page: filters and tabs kept in the address leave the form where it is.
  const blocker = useBlocker(({ currentLocation, nextLocation }) => when && currentLocation.pathname !== nextLocation.pathname);

  useEffect(() => {
    if (!when) return;
    atRisk.set(id, { title, message, leaveLabel });
    return () => void atRisk.delete(id);
  }, [when, id, title, message, leaveLabel]);

  useEffect(() => {
    if (!when) return;
    const ask = (e: BeforeUnloadEvent) => e.preventDefault();
    window.addEventListener('beforeunload', ask);
    const stop = () => window.removeEventListener('beforeunload', ask);
    // The page may be about to start over as someone else (#281). Nobody can choose to stay then.
    const forget = onSessionEnd(stop);
    return () => {
      stop();
      forget();
    };
  }, [when]);

  // Saved, or finished, while the question was open: there is nothing left to ask.
  useEffect(() => {
    if (!when && blocker.state === 'blocked') blocker.proceed();
  }, [when, blocker]);

  return (
    <LeaveQuestion
      warning={when && blocker.state === 'blocked' ? { title, message, leaveLabel } : null}
      onLeave={() => blocker.proceed?.()}
      onStay={() => blocker.reset?.()}
    />
  );
}
