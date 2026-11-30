import type { SysmonStatusInfo } from '../../api/contracts.gen';

/** 完整路径中的文件名（同时支持 \ 和 /） */
export function fileName(path: string): string {
  const parts = path.split(/[\\/]/);
  return parts.at(-1) || path;
}

export type ActivityView = 'process' | 'network';

export const activityViewOptions: readonly { value: ActivityView; label: string }[] = [
  { value: 'process', label: '进程启动' },
  { value: 'network', label: '网络连接' },
];

export const redactedCommandLineText = '仅管理员可见';

/** 镜像路径搜索的防抖时间 */
export const searchDebounceMs = 500;

/** 网络连接的方向：Sysmon 的 Initiated 为 true 表示本机发起 */
export function directionLabel(initiated: boolean): string {
  return initiated ? '本机发起' : '入站';
}

/** 目标：主机名优先，否则 IP */
export function destinationLabel(ip: string, hostname: string | null): string {
  return hostname ?? ip;
}

export const installHint =
  '行为日志需要微软 Sysmon。请从 Sysinternals 官网下载 Sysmon，在管理员终端执行以下命令：';
export const untrustedHint = '检测到的 Sysmon 不是微软签名的版本，已停止读取';
export const stoppedHint = 'Sysmon 服务已停止，行为日志暂停记录';
export const otherConfigHint =
  'Sysmon 正在运行，但使用的不是壁垒推荐的配置。如需使用推荐配置，请在管理员终端执行以下命令：';
export const unknownConfigHint =
  '无法确认 Sysmon 当前使用的配置。如需使用壁垒推荐的配置，请在管理员终端执行以下命令：';

export function runningRecommendedText(status: SysmonStatusInfo): string {
  return status.version
    ? `Sysmon 运行中（版本 ${status.version}），使用壁垒推荐配置`
    : 'Sysmon 运行中，使用壁垒推荐配置';
}
