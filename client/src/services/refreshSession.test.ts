import { describe, it, expect, vi, afterEach } from 'vitest';
import axios, { type AxiosAdapter } from 'axios';
import { getAccessToken, refreshSession } from './api';

const refused = (status: number, data: object = {}) => ({ isAxiosError: true, response: { status, data } });

/** A 429 on refresh must not sign anyone out: their session is still good (#267). */
describe('refreshSession', () => {
  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  it('waits as told on a 429 and keeps the session', async () => {
    vi.useFakeTimers();
    const post = vi.spyOn(axios, 'post').mockRejectedValueOnce(refused(429, { retryAfterSeconds: 7 })).mockResolvedValueOnce({ data: { token: 't' } });
    const result = refreshSession();
    await vi.advanceTimersByTimeAsync(6_900);
    expect(post).toHaveBeenCalledTimes(1);
    await vi.advanceTimersByTimeAsync(200);
    expect(await result).toEqual({ token: 't' });
    expect(getAccessToken()).toBe('t');
  });

  it('gives up after a second 429, and at once on anything else', async () => {
    vi.useFakeTimers();
    const post = vi.spyOn(axios, 'post').mockRejectedValue(refused(429, { retryAfterSeconds: 1 }));
    const result = refreshSession();
    await vi.advanceTimersByTimeAsync(1_100);
    expect(await result).toBeNull();
    expect(post).toHaveBeenCalledTimes(2);

    post.mockReset().mockRejectedValue(refused(401));
    expect(await refreshSession()).toBeNull();
    expect(post).toHaveBeenCalledTimes(1);
  });
});

describe('when a request has to renew the session (#281)', () => {
  const session = (userId: number) => ({ data: { token: `token-${userId}`, userId } });

  /** Every request is refused with a 401 until the token of user `accepts` is sent. */
  async function requestAfterRefreshAs(userId: number) {
    vi.spyOn(console, 'error').mockImplementation(() => {}); // jsdom cannot navigate, and says so
    const sent: unknown[] = [];
    const adapter: AxiosAdapter = async (config) => {
      sent.push(config.headers.Authorization);
      if (sent.length === 1) throw new axios.AxiosError('401', undefined, config, null, { status: 401, data: null, statusText: '', headers: {}, config });
      return { data: 'ok', status: 200, statusText: '', headers: {}, config };
    };
    // The API client copies axios's defaults when its module loads, so load a fresh one with this adapter.
    const original = axios.defaults.adapter;
    axios.defaults.adapter = adapter;
    vi.resetModules();
    const api = await import('./api');
    const { onSessionEnd } = await import('./session');
    axios.defaults.adapter = original;

    const post = vi.spyOn(axios, 'post').mockResolvedValueOnce(session(1));
    await api.refreshSession();
    post.mockResolvedValueOnce(session(userId));
    const ended = vi.fn();
    const stop = onSessionEnd(ended);
    const outcome: unknown = await api.getNotifications().catch(() => 'refused');
    stop();
    return { sent, ended, outcome };
  }

  afterEach(() => vi.restoreAllMocks());

  it('repeats the request for the same person', async () => {
    const { sent, ended, outcome } = await requestAfterRefreshAs(1);
    expect(outcome).toBe('ok');
    expect(sent).toHaveLength(2);
    expect(ended).not.toHaveBeenCalled();
  });

  it('forgets everything and does not repeat it when another tab signed in as someone else', async () => {
    const { sent, ended, outcome } = await requestAfterRefreshAs(2);
    expect(outcome).toBe('refused');
    expect(sent).toEqual(['Bearer token-1']);
    expect(ended).toHaveBeenCalledTimes(1);
  });
});
