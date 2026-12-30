import { describe, expect, it, vi } from 'vitest';
import { startCVUploadHub } from './signalr';
import { endSession } from './session';

const built = vi.hoisted(() => [] as { start: () => Promise<void>; stop: ReturnType<typeof vi.fn>; state: string }[]);
vi.mock('./api', () => ({ getAccessToken: () => 't' }));
vi.mock('@microsoft/signalr', () => {
  class HubConnectionBuilder {
    withUrl() { return this; }
    withAutomaticReconnect() { return this; }
    configureLogging() { return this; }
    build() {
      const connection = { start: vi.fn().mockResolvedValue(undefined), stop: vi.fn().mockResolvedValue(undefined), state: 'Disconnected' };
      built.push(connection);
      return connection;
    }
  }
  return { HubConnectionBuilder, HubConnectionState: { Disconnected: 'Disconnected' }, LogLevel: { Warning: 3 } };
});

describe('CV upload hub connection (#281)', () => {
  it('is stopped when the session ends, and the next user gets a new one', async () => {
    const first = await startCVUploadHub();
    expect(await startCVUploadHub()).toBe(first);

    endSession();
    expect(built[0].stop).toHaveBeenCalledTimes(1);

    expect(await startCVUploadHub()).not.toBe(first);
    expect(built).toHaveLength(2);
  });
});
