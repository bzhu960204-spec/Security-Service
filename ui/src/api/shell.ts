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

/** Desktop 本地设置（shell.getPreferences / shell.setPreferences），不经过服务 */
export interface DesktopPreferences {
  notificationsEnabled: boolean;
}
