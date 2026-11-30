import type { ApiClient } from './client';
import type { SafetyStatus, ServerInfo } from './contracts.gen';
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

  async getSafetyStatus(): Promise<SafetyStatus> {
    await delay();
    return {
      ceiling: 'ObserveOnly',
      sources: [
        { name: 'Baseline', ceiling: 'ObserveOnly', detail: '默认基线：只记录（模拟数据）' },
        { name: 'TrustedFile', ceiling: null, detail: '文件不存在' },
        { name: 'EnvironmentVariable', ceiling: null, detail: '未设置' },
        { name: 'HostProfile', ceiling: null, detail: '未设置' },
        { name: 'PanicFlag', ceiling: null, detail: '不存在' },
        { name: 'RuntimePanic', ceiling: null, detail: '未触发' },
        { name: 'UntrustedDataRoot', ceiling: null, detail: '受信任' },
      ],
      panicInProgress: false,
      degradedMode: false,
    };
  }

  onConnectionChanged(listener: (state: ConnectionState) => void): () => void {
    listener({ connected: true });
    return () => undefined;
  }
}
