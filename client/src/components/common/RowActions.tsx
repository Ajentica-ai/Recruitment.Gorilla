import type { ReactNode } from 'react';
import { MoreVertical } from 'lucide-react';

import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { useReadOnly } from '@/maintenance/readOnly';

/**
 * The overflow menu at the end of a table row.
 *
 * Why this exists: every list in the app used to end each row with one or more
 * full buttons — a red "Delete" on the candidates table, "Edit / Reset
 * password / Deactivate" on the users table. Two consequences, both bad:
 *
 *   1. The most destructive action in the product was rendered forty times per
 *      screen, in the app's danger colour, at full button weight. The loudest
 *      thing on the candidates page was the way to destroy a candidate.
 *   2. The actions column had to be as wide as the widest label, so on the
 *      users page it pushed the table past the viewport — which is where that
 *      page's horizontal scrollbar came from.
 *
 * A single icon trigger fixes both. The actions are one click further away,
 * which is the correct trade for operations performed rarely and never
 * accidentally.
 *
 * On Radix, so the menu portals out of the table's scroll container instead of
 * clipping at its edge.
 *
 * `side="left"`: a menu opened above or below the trigger always floats over a
 * neighbouring candidate's row. Downward it covered the next row (#65, #66);
 * the upward fix for #65 then covered the row above. To the left it sits on the
 * trigger's own row (or, in the stacked card layout below 1024px, inside its
 * own card), so it never hides another record. Radix still flips it to the right
 * when there is no room on the left.
 */
export default function RowActions({
  children,
  label = 'Row actions',
}: {
  children: ReactNode;
  /** Announced on the trigger — pass the record's name for a useful one. */
  label?: string;
}) {
  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button variant="ghost" size="iconSm" aria-label={label}>
          <MoreVertical strokeWidth={2} aria-hidden="true" />
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="center" side="left">{children}</DropdownMenuContent>
    </DropdownMenu>
  );
}

/** One entry. `tone="danger"` for a destructive one — the only place in a row
 *  where danger colour is spent, and it is behind a deliberate click. */
export function RowAction({
  icon,
  children,
  onClick,
  tone = 'default',
  disabled,
  write = false,
}: {
  icon?: ReactNode;
  children: ReactNode;
  onClick: () => void;
  tone?: 'default' | 'danger';
  disabled?: boolean;
  /** Changes data, so it is disabled in maintenance mode. */
  write?: boolean;
}) {
  const readOnly = useReadOnly();
  return (
    <DropdownMenuItem
      variant={tone === 'danger' ? 'destructive' : 'default'}
      onSelect={onClick}
      disabled={disabled || (write && readOnly)}
    >
      {icon}
      {children}
    </DropdownMenuItem>
  );
}

export { DropdownMenuSeparator as RowActionSeparator };
