import * as signalR from '@microsoft/signalr';
import { getAccessToken } from './api';
import { onSessionEnd } from './session';

export interface CVUploadProgressEvent {
  batchId: string;
  fileIndex: number;
  totalFiles: number;
  fileName: string;
  status: 'queued' | 'parsing' | 'completed' | 'error';
  percent: number;
  error?: string | null;
}

let connection: signalR.HubConnection | null = null;

// The connection is tied to the person who opened it, so the next one gets their own (#281).
onSessionEnd(() => {
  void connection?.stop();
  connection = null;
});

const getCVUploadHubConnection = (): signalR.HubConnection => {
  if (connection) return connection;

  const hubUrl = `${import.meta.env.BASE_URL.replace(/\/$/, '')}/hubs/cv-upload`;

  connection = new signalR.HubConnectionBuilder()
    .withUrl(hubUrl, {
      accessTokenFactory: () => getAccessToken() ?? '',
      withCredentials: true,
    })
    .withAutomaticReconnect([0, 2000, 5000, 10000])
    .configureLogging(signalR.LogLevel.Warning)
    .build();

  return connection;
};

export const startCVUploadHub = async (): Promise<signalR.HubConnection | null> => {
  try {
    const conn = getCVUploadHubConnection();
    if (conn.state === signalR.HubConnectionState.Disconnected) {
      await conn.start();
    }
    return conn;
  } catch (err) {
    console.warn('Failed to start SignalR connection for CV upload progress:', err);
    return null;
  }
};
