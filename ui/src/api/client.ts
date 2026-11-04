import type { ServerInfo } from './contracts.gen';
import type { ShellInfo } from './shell';

export interface ApiClient {
  getShellInfo(): Promise<ShellInfo>;
  getServerInfo(): Promise<ServerInfo>;
  /** 返回取消订阅函数 */
  onConnectionChanged(listener: (connected: boolean) => void): () => void;
}
