// Desktop 自身的类型（不来自 Contracts）
export interface ShellInfo {
  desktopVersion: string;
  environment: string;
  connected: boolean;
}

/** connection.changed 事件的内容；已连接时没有 reason */
export interface ConnectionState {
  connected: boolean;
  reason?: string | null;
}
