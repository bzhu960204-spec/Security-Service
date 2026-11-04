import type { ServerInfo } from './contracts.gen';
import type { ConnectionState, ShellInfo } from './shell';

export interface ApiClient {
  getShellInfo(): Promise<ShellInfo>;
  getServerInfo(): Promise<ServerInfo>;
  /** 返回取消订阅函数 */
  onConnectionChanged(listener: (state: ConnectionState) => void): () => void;
}
