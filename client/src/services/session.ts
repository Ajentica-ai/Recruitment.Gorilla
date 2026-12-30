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

const expiryHandlers = new Set<() => void>();

/** Runs `handler` when a request found that the session is over: seven days unused, or ended by an administrator (#291). */
export function onSessionExpired(handler: () => void): () => void {
  expiryHandlers.add(handler);
  return () => expiryHandlers.delete(handler);
}

export function sessionExpired(): void {
  expiryHandlers.forEach((handler) => handler());
}

/** What a tab tells the others, which share its refresh cookie and so its session (#284). */
export type SessionNews = { type: 'signed-in'; userId: number } | { type: 'signed-out' };

const channel = typeof BroadcastChannel === 'undefined' ? null : new BroadcastChannel('rg-session');

export function tellOtherTabs(news: SessionNews): void {
  channel?.postMessage(news);
}

/** Runs `handler` when another tab signs in or out. Returns a function that stops it. */
export function onOtherTab(handler: (news: SessionNews) => void): () => void {
  const listener = (event: MessageEvent<SessionNews>) => handler(event.data);
  channel?.addEventListener('message', listener);
  return () => channel?.removeEventListener('message', listener);
}
