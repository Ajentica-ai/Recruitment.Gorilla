import { createContext, useContext } from 'react';
import { isAxiosError } from 'axios';

/**
 * True while the platform is in maintenance mode. `AppShell` provides it. The default is false, so a component rendered
 * on its own (a test, the login page) behaves normally. The server refuses writes either way; this only stops offering them.
 */
export const ReadOnlyContext = createContext(false);

export const useReadOnly = (): boolean => useContext(ReadOnlyContext);

/** The API's refusal of a write during maintenance (503 with this code). */
export const isMaintenanceError = (err: unknown): boolean =>
  isAxiosError(err) && err.response?.status === 503 && err.response.data?.code === 'maintenance';
