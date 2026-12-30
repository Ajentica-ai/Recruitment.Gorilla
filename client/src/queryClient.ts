import { QueryClient } from '@tanstack/react-query';
import { onSessionEnd } from './services/session';

export const queryClient = new QueryClient();

// Cached answers belong to whoever asked. The next person on this tab must not see them, not even while a refetch runs (#281).
onSessionEnd(() => queryClient.clear());
