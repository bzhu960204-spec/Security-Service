import type {
  ActivityQuery,
  AdminCommandRequest,
  AdminCommandResult,
  ComplianceReportInfo,
  BootPerformanceInfo,
  BootPerformanceRequest,
  DefenderStatusInfo,
  DefenderThreatInfo,
  EventPage,
  EventQueryRequest,
  EventStats,
  EventStatsRequest,
  FeatureInfo,
  MutationPage,
  MutationQueryRequest,
  MutationResult,
  NetworkActivityPage,
  ProcessActivityPage,
  SafetyStatus,
  ServerInfo,
  ServerNotification,
  StartDefenderScanRequest,
  SysmonStatusInfo,
} from './contracts.gen';
import type { ConnectionState, DesktopPreferences, ShellInfo } from './shell';

export interface ApiClient {
  getShellInfo(): Promise<ShellInfo>;
  /** Desktop 本地设置（T1.13） */
  getPreferences(): Promise<DesktopPreferences>;
  /** 写入 Desktop 本地设置，返回写入后的值 */
  setPreferences(preferences: DesktopPreferences): Promise<DesktopPreferences>;
  getServerInfo(): Promise<ServerInfo>;
  getSafetyStatus(): Promise<SafetyStatus>;
  getFeatures(): Promise<FeatureInfo[]>;
  queryEvents(request: EventQueryRequest): Promise<EventPage>;
  getEventStats(request: EventStatsRequest): Promise<EventStats>;
  queryMutations(request: MutationQueryRequest): Promise<MutationPage>;
  /** 最新的合规报告；从未检查过 → null（ADR-0010） */
  getComplianceReport(): Promise<ComplianceReportInfo | null>;
  /** 立即运行一次合规检查；30 秒内重复调用 → RateLimited */
  runComplianceCheck(): Promise<ComplianceReportInfo>;
  /** 最近几次开机的耗时；日志不可读时 available 为 false */
  getBootPerformance(request: BootPerformanceRequest): Promise<BootPerformanceInfo>;
  /** Defender 防护状态与壁垒发起的、正在进行的扫描 / 更新 */
  getDefenderStatus(): Promise<DefenderStatusInfo>;
  /** Defender 威胁记录（按检测时间倒序；不含文件路径，ADR-0009 §6） */
  getDefenderThreats(): Promise<DefenderThreatInfo[]>;
  /** 快速 / 全盘扫描（Operate）；立即返回，不等待扫描结束 */
  startDefenderScan(request: StartDefenderScanRequest): Promise<MutationResult>;
  /** 更新病毒库（Operate）；立即返回 */
  updateDefenderSignatures(): Promise<MutationResult>;
  /** Sysmon 是否安装、运行，配置是否为推荐配置（T1.11） */
  getSysmonStatus(): Promise<SysmonStatusInfo>;
  /** 行为日志：进程启动；无权查看的命令行为 null 且 commandLineRedacted 为 true */
  queryProcessActivity(query: ActivityQuery): Promise<ProcessActivityPage>;
  /** 行为日志：网络连接 */
  queryNetworkActivity(query: ActivityQuery): Promise<NetworkActivityPage>;
  /** 经 UAC 启动 bulwark-cli 执行白名单中的管理员命令（ADR-0009 §5.2） */
  runAdminCommand(request: AdminCommandRequest): Promise<AdminCommandResult>;
  /** 返回取消订阅函数 */
  onConnectionChanged(listener: (state: ConnectionState) => void): () => void;
  /** 服务端推送只是提示，收到后重新查询（ADR-0009 §4）。返回取消订阅函数 */
  onServerNotification(listener: (notification: ServerNotification) => void): () => void;
  /** Desktop 要求跳转到某个路径（点击系统通知，shell.navigate）。调用方负责校验路径。返回取消订阅函数 */
  onNavigate(listener: (path: string) => void): () => void;
}
