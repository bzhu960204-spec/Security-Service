import type { ApiClient } from './client';
import type { ServerInfo } from './contracts.gen';
import type { ConnectionState, ShellInfo } from './shell';

const mockDelayMs = 200;

function delay(): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, mockDelayMs));
}

export class MockApiClient implements ApiClient {
  private readonly startedAt = Date.now();

  async getShellInfo(): Promise<ShellInfo> {
    await delay();
    return { desktopVersion: '0.1.0-mock', environment: 'Development', connected: true };
  }

  async getServerInfo(): Promise<ServerInfo> {
    await delay();
    return {
      productVersion: '0.1.0-mock',
      apiVersion: 1,
      environment: 'Development',
      startedAtUtc: new Date(this.startedAt).toISOString(),
      uptimeSeconds: Math.floor((Date.now() - this.startedAt) / 1000),
    };
  }

  onConnectionChanged(listener: (state: ConnectionState) => void): () => void {
    listener({ connected: true });
    return () => undefined;
  }
}
