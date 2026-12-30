import type { ReactNode } from 'react';

export interface LeaveWarning {
  title: string;
  message: ReactNode;
  leaveLabel: string;
}

/** Everything on screen that would be lost now. `UnsavedChangesGuard` fills it, `useAskBeforeLeaving` reads it (#292). */
export const atRisk = new Map<string, LeaveWarning>();
