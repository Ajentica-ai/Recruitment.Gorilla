import { useState } from 'react';
import { atRisk, type LeaveWarning } from '@/lib/unsavedWork';
import LeaveQuestion from './LeaveQuestion';

/**
 * The same question for controls that take a form off the screen without changing the page, such as tabs, and for signing out.
 * `ask(action)` runs the action at once when nothing would be lost. Render `question` anywhere in the component.
 */
export function useAskBeforeLeaving() {
  const [pending, setPending] = useState<{ warning: LeaveWarning; action: () => void } | null>(null);
  /** True when it had to ask, so nothing has happened yet. */
  const ask = (action: () => void): boolean => {
    const [warning] = atRisk.values();
    if (warning) setPending({ warning, action });
    else action();
    return warning !== undefined;
  };
  const question = (
    <LeaveQuestion
      warning={pending?.warning ?? null}
      onLeave={() => {
        setPending(null);
        pending?.action();
      }}
      onStay={() => setPending(null)}
    />
  );
  return { ask, question };
}
