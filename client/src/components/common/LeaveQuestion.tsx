import type { LeaveWarning } from '@/lib/unsavedWork';
import ConfirmModal from './ConfirmModal';

/** "Leave without saving?", for `UnsavedChangesGuard` and `useAskBeforeLeaving`. */
export default function LeaveQuestion({
  warning,
  onLeave,
  onStay,
}: {
  warning: LeaveWarning | null;
  onLeave: () => void;
  onStay: () => void;
}) {
  return (
    <ConfirmModal
      show={warning !== null}
      title={warning?.title ?? ''}
      confirmLabel={warning?.leaveLabel}
      cancelLabel="Stay"
      write={false} // Nobody may be held on a page because nothing can be saved.
      onConfirm={onLeave}
      onCancel={onStay}
    >
      {warning?.message}
    </ConfirmModal>
  );
}
