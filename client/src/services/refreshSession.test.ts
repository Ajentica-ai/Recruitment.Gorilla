import { describe, it, expect, vi, afterEach } from 'vitest';
import axios from 'axios';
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
