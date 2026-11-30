import type {
  AdminCommandRequest,
  AdminCommandResult,
  BootPerformanceInfo,
  BootPerformanceRequest,
  EventPage,
  EventQueryRequest,
  EventStats,
  EventStatsRequest,
  FeatureInfo,
  MutationPage,
  MutationQueryRequest,
  SafetyStatus,
  ServerInfo,
  ServerNotification,
} from './contracts.gen';
import type { ConnectionState, ShellInfo } from './shell';

export interface ApiClient {
  getShellInfo(): Promise<ShellInfo>;
  getServerInfo(): Promise<ServerInfo>;
  getSafetyStatus(): Promise<SafetyStatus>;
  getFeatures(): Promise<FeatureInfo[]>;
  queryEvents(request: EventQueryRequest): Promise<EventPage>;
  getEventStats(request: EventStatsRequest): Promise<EventStats>;
  queryMutations(request: MutationQueryRequest): Promise<MutationPage>;
  /** 最近几次开机的耗时；日志不可读时 available 为 false */
  getBootPerformance(request: BootPerformanceRequest): Promise<BootPerformanceInfo>;
  /** 经 UAC 启动 bulwark-cli 执行白名单中的管理员命令（ADR-0009 §5.2） */
  runAdminCommand(request: AdminCommandRequest): Promise<AdminCommandResult>;
  /** 返回取消订阅函数 */
  onConnectionChanged(listener: (state: ConnectionState) => void): () => void;
  /** 服务端推送只是提示，收到后重新查询（ADR-0009 §4）。返回取消订阅函数 */
  onServerNotification(listener: (notification: ServerNotification) => void): () => void;
}
