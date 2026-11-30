import type { WebViewLike } from '../types/webview';
import type { ApiClient } from './client';
import {
  RpcErrorCodes,
  type ActivityQuery,
  type AdminCommandRequest,
  type AdminCommandResult,
  type ComplianceReportInfo,
  type BootPerformanceInfo,
  type BootPerformanceRequest,
  type DefenderStatusInfo,
  type DefenderThreatInfo,
  type EventPage,
  type EventQueryRequest,
  type EventSeverityLevel,
  type EventStats,
  type EventStatsRequest,
  type FeatureInfo,
  type MutationPage,
  type MutationQueryRequest,
  type MutationResult,
  type NetworkActivityPage,
  type NotificationTopic,
  type ProcessActivityPage,
  type SafetyStatus,
  type ServerInfo,
  type ServerNotification,
  type StartDefenderScanRequest,
  type SysmonStatusInfo,
} from './contracts.gen';
import { ApiError } from './errors';
import type { ConnectionState, DesktopPreferences, ShellInfo } from './shell';

const requestTimeoutMs = 30_000;

// 管理员命令要等待用户在 UAC 中确认，且 Cli 自己有超时：不在网页侧限时（ADR-0009 §5.2）
const noTimeout = 0;

const notificationTopics: readonly NotificationTopic[] = [
  'EventsAppended',
  'SafetyChanged',
  'FeaturesChanged',
  'DefenderChanged',
  'ComplianceChanged',
  'AutostartChanged',
];

const severityLevels: readonly EventSeverityLevel[] = ['Info', 'Warning', 'Critical'];

interface PendingRequest {
  resolve: (value: unknown) => void;
  reject: (reason: ApiError) => void;
  timer: ReturnType<typeof setTimeout> | undefined;
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null;
}

function toApiError(error: unknown): ApiError {
  if (isRecord(error)) {
    const code = typeof error.code === 'number' ? error.code : RpcErrorCodes.InternalError;
    const message = typeof error.message === 'string' ? error.message : '未知错误';
    const correlationId = typeof error.correlationId === 'string' ? error.correlationId : null;
    return new ApiError(code, message, correlationId);
  }
  return new ApiError(RpcErrorCodes.InternalError, '未知错误', null);
}

/** ADR-0008 §3 的桥接协议：通过 WebView2 的 postMessage 与 Desktop 通信。 */
export class BridgeApiClient implements ApiClient {
  private readonly webview: WebViewLike;
  private readonly timeoutMs: number;
  private readonly pending = new Map<string, PendingRequest>();
  private readonly connectionListeners = new Set<(state: ConnectionState) => void>();
  private readonly notificationListeners = new Set<(notification: ServerNotification) => void>();
  private readonly navigateListeners = new Set<(path: string) => void>();

  constructor(webview: WebViewLike, timeoutMs: number = requestTimeoutMs) {
    this.webview = webview;
    this.timeoutMs = timeoutMs;
    this.webview.addEventListener('message', this.handleMessage);
  }

  getShellInfo(): Promise<ShellInfo> {
    return this.request<ShellInfo>('shell.getInfo');
  }

  getPreferences(): Promise<DesktopPreferences> {
    return this.request<DesktopPreferences>('shell.getPreferences');
  }

  // 只发送这一个字段：桥接器拒绝多余字段
  setPreferences(preferences: DesktopPreferences): Promise<DesktopPreferences> {
    return this.request<DesktopPreferences>('shell.setPreferences', {
      notificationsEnabled: preferences.notificationsEnabled,
    });
  }

  getServerInfo(): Promise<ServerInfo> {
    return this.request<ServerInfo>('user.getServerInfo');
  }

  getSafetyStatus(): Promise<SafetyStatus> {
    return this.request<SafetyStatus>('user.getSafetyStatus');
  }

  getFeatures(): Promise<FeatureInfo[]> {
    return this.request<FeatureInfo[]>('user.getFeatures');
  }

  queryEvents(request: EventQueryRequest): Promise<EventPage> {
    return this.request<EventPage>('user.queryEvents', request);
  }

  getEventStats(request: EventStatsRequest): Promise<EventStats> {
    return this.request<EventStats>('user.getEventStats', request);
  }

  queryMutations(request: MutationQueryRequest): Promise<MutationPage> {
    return this.request<MutationPage>('user.queryMutations', request);
  }

  getComplianceReport(): Promise<ComplianceReportInfo | null> {
    return this.request<ComplianceReportInfo | null>('user.getComplianceReport');
  }

  runComplianceCheck(): Promise<ComplianceReportInfo> {
    return this.request<ComplianceReportInfo>('user.runComplianceCheck');
  }

  getBootPerformance(request: BootPerformanceRequest): Promise<BootPerformanceInfo> {
    return this.request<BootPerformanceInfo>('user.getBootPerformance', request);
  }

  getDefenderStatus(): Promise<DefenderStatusInfo> {
    return this.request<DefenderStatusInfo>('user.getDefenderStatus');
  }

  getDefenderThreats(): Promise<DefenderThreatInfo[]> {
    return this.request<DefenderThreatInfo[]>('user.getDefenderThreats');
  }

  // 只发送 kind：桥接器拒绝多余字段
  startDefenderScan(request: StartDefenderScanRequest): Promise<MutationResult> {
    return this.request<MutationResult>('user.startDefenderScan', { kind: request.kind });
  }

  updateDefenderSignatures(): Promise<MutationResult> {
    return this.request<MutationResult>('user.updateDefenderSignatures');
  }

  getSysmonStatus(): Promise<SysmonStatusInfo> {
    return this.request<SysmonStatusInfo>('user.getSysmonStatus');
  }

  queryProcessActivity(query: ActivityQuery): Promise<ProcessActivityPage> {
    return this.request<ProcessActivityPage>('user.queryProcessActivity', query);
  }

  queryNetworkActivity(query: ActivityQuery): Promise<NetworkActivityPage> {
    return this.request<NetworkActivityPage>('user.queryNetworkActivity', query);
  }

  runAdminCommand(request: AdminCommandRequest): Promise<AdminCommandResult> {
    return this.request<AdminCommandResult>('shell.runAdminCommand', request, noTimeout);
  }

  onConnectionChanged(listener: (state: ConnectionState) => void): () => void {
    this.connectionListeners.add(listener);
    return () => {
      this.connectionListeners.delete(listener);
    };
  }

  onServerNotification(listener: (notification: ServerNotification) => void): () => void {
    this.notificationListeners.add(listener);
    return () => {
      this.notificationListeners.delete(listener);
    };
  }

  onNavigate(listener: (path: string) => void): () => void {
    this.navigateListeners.add(listener);
    return () => {
      this.navigateListeners.delete(listener);
    };
  }

  dispose(): void {
    this.webview.removeEventListener('message', this.handleMessage);
    for (const request of this.pending.values()) {
      clearTimeout(request.timer);
    }
    this.pending.clear();
    this.connectionListeners.clear();
    this.notificationListeners.clear();
    this.navigateListeners.clear();
  }

  /** timeoutMs 为 0 表示不限时 */
  private request<T>(method: string, params: unknown = {}, timeoutMs = this.timeoutMs): Promise<T> {
    const id = crypto.randomUUID();
    return new Promise<T>((resolve, reject) => {
      const timer =
        timeoutMs > 0
          ? setTimeout(() => {
              this.pending.delete(id);
              reject(new ApiError(RpcErrorCodes.Timeout, '请求超时', null));
            }, timeoutMs)
          : undefined;
      this.pending.set(id, { resolve: (value) => resolve(value as T), reject, timer });
      this.webview.postMessage({ type: 'request', id, method, params });
    });
  }

  private readonly handleMessage = (event: MessageEvent<unknown>): void => {
    const message = event.data;
    if (!isRecord(message)) {
      return;
    }

    if (message.type === 'response' && typeof message.id === 'string') {
      const request = this.pending.get(message.id);
      if (!request) {
        return;
      }
      this.pending.delete(message.id);
      clearTimeout(request.timer);
      if (message.error !== undefined && message.error !== null) {
        request.reject(toApiError(message.error));
      } else {
        request.resolve(message.result);
      }
      return;
    }

    if (message.type === 'event' && message.name === 'connection.changed') {
      const payload = message.payload;
      if (isRecord(payload) && typeof payload.connected === 'boolean') {
        const state: ConnectionState = {
          connected: payload.connected,
          reason: typeof payload.reason === 'string' ? payload.reason : null,
        };
        for (const listener of [...this.connectionListeners]) {
          listener(state);
        }
      }
      return;
    }

    if (message.type === 'event' && message.name === 'server.notification') {
      const notification = toServerNotification(message.payload);
      if (notification) {
        for (const listener of [...this.notificationListeners]) {
          listener(notification);
        }
      }
      return;
    }

    if (message.type === 'event' && message.name === 'shell.navigate') {
      const payload = message.payload;
      if (isRecord(payload) && typeof payload.path === 'string') {
        for (const listener of [...this.navigateListeners]) {
          listener(payload.path);
        }
      }
    }
  };
}

function toServerNotification(payload: unknown): ServerNotification | null {
  if (!isRecord(payload)) {
    return null;
  }
  const topic = notificationTopics.find((t) => t === payload.topic);
  if (!topic) {
    return null;
  }
  const maxSeverity = severityLevels.find((s) => s === payload.maxSeverity) ?? null;
  return { topic, maxSeverity };
}
