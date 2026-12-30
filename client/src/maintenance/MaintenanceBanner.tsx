import { Link } from 'react-router-dom';
import { Construction } from 'lucide-react';

import { useOptionalAuth } from '../auth/AuthContext';
import { useReadOnly } from './readOnly';

/** The strip under the top bar on every page while the platform is in maintenance mode. */
export default function MaintenanceBanner() {
  const readOnly = useReadOnly();
  const canSwitchOff = useOptionalAuth()?.isAdminOrAbove ?? false;
  if (!readOnly) return null;

  return (
    <div
      role="status"
      className="flex items-start gap-2.5 border-b border-[var(--warning-border)] bg-warning-muted px-4 py-2.5 text-[length:var(--text-sm)] leading-[var(--leading-normal)] text-[var(--warning-text-strong)] print:hidden"
    >
      <Construction className="mt-px size-4 shrink-0" aria-hidden="true" />
      <span className="min-w-0">
        <strong>The platform is under maintenance.</strong> You can view everything, but adding, editing and deleting are
        disabled for now.
        {canSwitchOff && (
          <>
            {' '}
            <Link to="/configuration?tab=maintenance" className="font-semibold underline">
              Manage maintenance mode
            </Link>
          </>
        )}
      </span>
    </div>
  );
}
