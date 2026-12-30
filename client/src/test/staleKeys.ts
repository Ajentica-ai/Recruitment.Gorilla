import type { QueryClient, QueryKey } from '@tanstack/react-query';

/**
 * Puts something in the cache under each key and returns a function that says which of them have been marked out of date since.
 * Unlike a spy on `invalidateQueries`, this fails for a key that no query uses.
 */
export function watchKeys(client: QueryClient, keys: Record<string, QueryKey>) {
  for (const key of Object.values(keys)) client.setQueryData(key, 'cached');
  return () => Object.keys(keys).filter((name) => client.getQueryState(keys[name])?.isInvalidated);
}
