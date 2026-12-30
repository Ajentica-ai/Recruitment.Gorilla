import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { getMaintenance, setMaintenance } from '../../services/api';
import { queryKeys } from '../../queryKeys';
import { useToast } from '../../components/ToastStack';
import ConfirmModal from '../../components/common/ConfirmModal';
import EmptyState from '../../components/common/EmptyState';
import { SkeletonRows } from '../../components/common/Loading';
import SectionCard from '../../components/common/SectionCard';
import { serverErrorMessage } from '@/lib/evaluationShares';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';

/** Puts the whole platform into read-only maintenance mode, and back. Admin and above. */
export default function MaintenanceTab() {
  const { addToast } = useToast();
  const queryClient = useQueryClient();
  const [confirming, setConfirming] = useState(false);
  const { data, isError, refetch } = useQuery({ queryKey: queryKeys.maintenance, queryFn: getMaintenance });

  const change = useMutation({
    mutationFn: setMaintenance,
    onSuccess: (status) => {
      queryClient.setQueryData(queryKeys.maintenance, status);
      setConfirming(false);
      addToast(status.enabled ? 'Maintenance mode is on.' : 'Maintenance mode is off.');
    },
  });
  const error = change.isError ? serverErrorMessage(change.error, 'Could not change maintenance mode.') : '';

  // Without the current state, neither button would be known to be the right one.
  if (!data && isError)
    return (
      <EmptyState
        variant="error"
        title="Couldn't load maintenance mode"
        action={<Button variant="outline" onClick={() => void refetch()}>Try again</Button>}
      />
    );
  if (!data) return <SkeletonRows rows={2} label="Loading maintenance mode" />;

  return (
    <SectionCard
      className="max-w-3xl"
      title="Maintenance mode"
      description="Makes the whole platform read-only for every user, including admins. Everyone sees a warning on every page."
      actions={<Badge variant={data.enabled ? 'warning' : 'neutral'}>{data.enabled ? 'On' : 'Off'}</Badge>}
    >
      <div className="flex flex-col items-start gap-3">
        {data.updatedAt && (
          <p className="mb-0 text-[length:var(--text-sm)] text-muted-foreground">
            Turned {data.enabled ? 'on' : 'off'} {new Date(data.updatedAt).toLocaleString()}.
          </p>
        )}
        {/* Neither button is marked `write`: this is the one change that must work during maintenance. */}
        {data.enabled ? (
          <Button disabled={change.isPending} onClick={() => change.mutate(false)}>
            {change.isPending ? 'Turning off…' : 'Turn off maintenance mode'}
          </Button>
        ) : (
          <Button
            variant="outline"
            onClick={() => {
              change.reset();
              setConfirming(true);
            }}
          >
            Turn on maintenance mode
          </Button>
        )}
        {error && !confirming && (
          <p role="alert" className="mb-0 text-[length:var(--text-sm)] text-[var(--danger-text)]">{error}</p>
        )}
      </div>

      <ConfirmModal
        show={confirming}
        title="Turn on maintenance mode?"
        confirmLabel="Turn on"
        pendingLabel="Turning on…"
        confirmVariant="default"
        pending={change.isPending}
        error={error}
        onConfirm={() => change.mutate(true)}
        onCancel={() => setConfirming(false)}
      >
        Nobody will be able to add, edit or delete anything until an admin turns it off. Work that someone has open and
        not saved cannot be saved until then.
      </ConfirmModal>
    </SectionCard>
  );
}
