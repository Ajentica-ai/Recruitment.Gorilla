/**
 * What has to be forgotten when a person's session ends (#281). Whatever holds one person's data registers here, so signing
 * out does not need to know who that is, and a new cache cannot be missed by editing the wrong file.
 */
const handlers = new Set<() => void>();

/** Runs `handler` whenever a session ends. Returns a function that stops it. */
export function onSessionEnd(handler: () => void): () => void {
  handlers.add(handler);
  return () => handlers.delete(handler);
}

export function endSession(): void {
  handlers.forEach((handler) => handler());
}
