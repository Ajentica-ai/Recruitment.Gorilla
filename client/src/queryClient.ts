import { MutationCache, QueryClient } from '@tanstack/react-query';
import { isMaintenanceError } from './maintenance/readOnly';
import { queryKeys } from './queryKeys';
import { onSessionEnd } from './services/session';

export const queryClient = new QueryClient({
  mutationCache: new MutationCache({
    // Maintenance began since the last check: show the banner now instead of at the next one.
    onError: (err) => {
      if (isMaintenanceError(err)) void queryClient.invalidateQueries({ queryKey: queryKeys.maintenance });
    },
  }),
});

// Cached answers belong to whoever asked. The next person on this tab must not see them, not even while a refetch runs (#281).
onSessionEnd(() => queryClient.clear());
