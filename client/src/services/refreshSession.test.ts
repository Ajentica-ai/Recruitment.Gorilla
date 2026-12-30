import { describe, it, expect, vi, afterEach } from 'vitest';
import axios, { type AxiosAdapter } from 'axios';
import { forgetSession, getAccessToken, refreshSession } from './api';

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
  async function requestAfterRefreshAs(userId: number, sentBy: 'user 1' | 'nobody' = 'user 1') {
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
    if (sentBy === 'nobody') api.forgetSession();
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

  it('never repeats a request that was sent between two people (#284)', async () => {
    const { sent, outcome } = await requestAfterRefreshAs(2, 'nobody');
    expect(outcome).toBe('refused');
    expect(sent).toHaveLength(1);
  });

  it('forgets everything and does not repeat it when another tab signed in as someone else', async () => {
    const { sent, ended, outcome } = await requestAfterRefreshAs(2);
    expect(outcome).toBe('refused');
    expect(sent).toEqual(['Bearer token-1']);
    expect(ended).toHaveBeenCalledTimes(1);
  });
});

describe('one session, several askers (#284)', () => {
  const answer = (token: string) => ({ data: { token, userId: 1 } });
  /** A POST that waits until the test answers it. */
  const held = () => {
    let release!: (value: unknown) => void;
    const post = vi.spyOn(axios, 'post').mockReturnValueOnce(new Promise((resolve) => { release = resolve; }));
    return { post, release };
  };

  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it('asks once for everyone who asks at the same moment, as StrictMode does', async () => {
    const { post, release } = held();
    const both = Promise.all([refreshSession(), refreshSession()]);
    release(answer('one'));
    expect(await both).toEqual([{ token: 'one', userId: 1 }, { token: 'one', userId: 1 }]);
    expect(post).toHaveBeenCalledTimes(1);

    post.mockResolvedValueOnce(answer('two'));
    expect(await refreshSession()).toMatchObject({ token: 'two' });
  });

  it('takes its turn among the tabs where the browser has locks', async () => {
    const request = vi.fn((_name: string, work: () => Promise<unknown>) => work());
    vi.stubGlobal('navigator', { ...navigator, locks: { request } });
    vi.spyOn(axios, 'post').mockResolvedValue(answer('t'));
    await refreshSession();
    expect(request).toHaveBeenCalledWith('rg-session', expect.any(Function));
  });

  it('stays signed out when an answer arrives after signing out', async () => {
    const { post, release } = held();
    const late = refreshSession();
    forgetSession();
    // Someone signs in meanwhile. The late answer must not take their place either.
    post.mockResolvedValueOnce(answer('new'));
    await refreshSession();
    release(answer('late'));
    expect(await late).toBeNull();
    expect(getAccessToken()).toBe('new');
  });
});

it('says the session expired when it cannot be renewed, and leaves the page alone (#291)', async () => {
  const errors = vi.spyOn(console, 'error').mockImplementation(() => {}); // where jsdom reports a page load
  const original = axios.defaults.adapter;
  axios.defaults.adapter = async (config) => {
    throw new axios.AxiosError('401', undefined, config, null, { status: 401, data: null, statusText: '', headers: {}, config });
  };
  vi.resetModules();
  const api = await import('./api');
  const { onSessionExpired } = await import('./session');
  axios.defaults.adapter = original;
  vi.spyOn(axios, 'post').mockRejectedValue(refused(401));
  const expired = vi.fn();
  const stop = onSessionExpired(expired);

  await expect(api.getNotifications()).rejects.toMatchObject({ response: { status: 401 } });

  expect(expired).toHaveBeenCalledTimes(1);
  expect(errors).not.toHaveBeenCalled();
  stop();
  vi.restoreAllMocks();
});
