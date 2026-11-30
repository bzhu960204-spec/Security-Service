import type { ApiClient } from './client';
import type {
  AdminCommandResult,
  BootPerformanceInfo,
  BootPerformanceRequest,
  BootRecordInfo,
  EventPage,
  EventQueryRequest,
  EventStats,
  EventStatsRequest,
  FeatureInfo,
  MutationInfo,
  MutationKindValue,
  MutationPage,
  MutationQueryRequest,
  MutationStatusValue,
  SafetyStatus,
  SecurityEventInfo,
  ServerInfo,
} from './contracts.gen';
import type { ConnectionState, ShellInfo } from './shell';

const mockDelayMs = 200;
const adminCommandDelayMs = 800;

function delay(ms: number = mockDelayMs): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

const mockFeatures: FeatureInfo[] = [
  feature('defender.actions', '病毒查杀操作', '快速扫描、全盘扫描、更新病毒库', false, 'Running'),
  feature('defender.monitor', 'Defender 监控', '每 60 秒读取防护状态与新威胁', true, 'Running'),
  feature('compliance.check', '合规检查', '定时检查系统安全设置', true, 'Running'),
  feature('compliance.remediate', '合规一键修复', '修复不达标的安全设置', false, 'Running'),
  {
    ...feature(
      'autostart.guard',
      '自启动守护',
      '监控自启动项并回滚未经允许的变化',
      true,
      'Faulted',
    ),
    configuredMode: 'Enforce',
    lastError: '运行失败，将自动重试（模拟数据）',
    consecutiveFailures: 2,
  },
  {
    ...feature('activity.sysmon', '行为日志', '读取 Sysmon 事件', true, 'Disabled'),
    configuredMode: 'Disabled',
    effectiveMode: 'Disabled',
  },
];

function feature(
  id: string,
  displayName: string,
  description: string,
  hasRunner: boolean,
  state: FeatureInfo['state'],
): FeatureInfo {
  return {
    id,
    displayName,
    description,
    configuredMode: 'Audit',
    effectiveMode: 'Audit',
    hasRunner,
    state,
    lastError: null,
    consecutiveFailures: 0,
    nextRetryAt: null,
  };
}

const mutationBase = Date.parse('2026-11-30T08:00:00Z');
const mutationKinds: MutationKindValue[] = ['Intercept', 'Remediate', 'Operate'];
const mutationStatuses: MutationStatusValue[] = ['Applied', 'Applied', 'Reverted', 'Failed'];

// 60 条，按 id 倒序分页
const mockMutations: MutationInfo[] = Array.from({ length: 60 }, (_, index) => {
  const id = 60 - index;
  const status = mutationStatuses[id % mutationStatuses.length] ?? 'Applied';
  const kind = mutationKinds[id % mutationKinds.length] ?? 'Intercept';
  const createdAt = new Date(mutationBase - index * 3_600_000).toISOString();
  return {
    id,
    feature: kind === 'Remediate' ? 'compliance.remediate' : 'autostart.guard',
    kind,
    subject: `模拟对象 ${id}`,
    description:
      kind === 'Remediate' ? `修复合规项（模拟 ${id}）` : `回滚自启动项变化（模拟 ${id}）`,
    status,
    revertible: kind !== 'Operate' && status === 'Applied',
    createdAt,
    appliedAt: status === 'Applied' || status === 'Reverted' ? createdAt : null,
    revertedAt: status === 'Reverted' ? createdAt : null,
  };
});

const mockEvents: SecurityEventInfo[] = [
  {
    id: 3,
    occurredAt: '2026-11-30T08:05:00Z',
    category: 'autostart',
    kind: 'autostart.added',
    severity: 'Warning',
    feature: 'autostart.guard',
    outcome: 'Observed',
    subject: 'HKCU\\…\\Run: Updater',
    summary: '新增自启动项 Updater（模拟数据）',
    correlationId: null,
  },
  {
    id: 2,
    occurredAt: '2026-11-30T08:01:00Z',
    category: 'compliance',
    kind: 'compliance.status_changed',
    severity: 'Info',
    feature: 'compliance.check',
    outcome: 'Observed',
    subject: 'firewall.profiles',
    summary: '防火墙检查结果变为达标（模拟数据）',
    correlationId: null,
  },
  {
    id: 1,
    occurredAt: '2026-11-30T08:00:00Z',
    category: 'system',
    kind: 'service.started',
    severity: 'Info',
    feature: null,
    outcome: 'Observed',
    subject: null,
    summary: '壁垒服务已启动（模拟数据）',
    correlationId: null,
  },
];

const bootBase = Date.parse('2026-11-30T00:30:00Z');
const bootSeconds = [48, 31, 27, 55, 36, 25, 42, 60, 33, 29];

// 10 次开机（按时间倒序），耗时 25–60 秒；最近一次有 3 个拖慢项，第 4 次有 1 个，其余没有
const mockBoots: BootRecordInfo[] = bootSeconds.map((seconds, index) => {
  const bootTimeMs = seconds * 1000;
  const mainPathBootTimeMs = Math.round(bootTimeMs * 0.6);
  return {
    bootStartedAt: new Date(bootBase - index * 86_400_000).toISOString(),
    bootTimeMs,
    mainPathBootTimeMs,
    postBootTimeMs: bootTimeMs - mainPathBootTimeMs,
    degradations:
      index === 0
        ? [
            {
              kind: 'Application',
              name: 'OneDrive.exe',
              friendlyName: 'Microsoft OneDrive',
              totalTimeMs: 9_800,
              degradationTimeMs: 6_200,
            },
            {
              kind: 'Service',
              name: 'Spooler',
              friendlyName: '打印后台处理程序',
              totalTimeMs: 4_100,
              degradationTimeMs: 3_400,
            },
            {
              kind: 'Driver',
              name: 'examplevpn.sys',
              friendlyName: '示例 VPN 驱动',
              totalTimeMs: 2_300,
              degradationTimeMs: 1_900,
            },
          ]
        : index === 3
          ? [
              {
                kind: 'Other',
                name: '后台优化',
                friendlyName: null,
                totalTimeMs: 12_000,
                degradationTimeMs: 8_500,
              },
            ]
          : [],
  };
});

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

  async getFeatures(): Promise<FeatureInfo[]> {
    await delay();
    return mockFeatures.map((item) => ({ ...item }));
  }

  async queryEvents(request: EventQueryRequest): Promise<EventPage> {
    await delay();
    const items = mockEvents
      .filter((item) => request.beforeId === null || item.id < request.beforeId)
      .filter((item) => request.category === null || item.category === request.category)
      .slice(0, request.limit);
    return { items, nextBeforeId: null };
  }

  async getEventStats(request: EventStatsRequest): Promise<EventStats> {
    await delay();
    const from = Date.parse(request.from);
    const items = mockEvents.filter((item) => Date.parse(item.occurredAt) >= from);
    const byCategory: Record<string, number> = {};
    for (const item of items) {
      byCategory[item.category] = (byCategory[item.category] ?? 0) + 1;
    }
    return {
      total: items.length,
      byCategory,
      info: items.filter((item) => item.severity === 'Info').length,
      warning: items.filter((item) => item.severity === 'Warning').length,
      critical: items.filter((item) => item.severity === 'Critical').length,
    };
  }

  async queryMutations(request: MutationQueryRequest): Promise<MutationPage> {
    await delay();
    const remaining = mockMutations.filter(
      (item) => request.beforeId === null || item.id < request.beforeId,
    );
    const items = remaining.slice(0, request.limit);
    const last = items.at(-1);
    return {
      items,
      nextBeforeId: remaining.length > items.length && last ? last.id : null,
    };
  }

  async getBootPerformance(request: BootPerformanceRequest): Promise<BootPerformanceInfo> {
    await delay();
    return { available: true, unavailableReason: null, boots: mockBoots.slice(0, request.count) };
  }

  // 模拟实现不弹 UAC，固定返回成功
  async runAdminCommand(): Promise<AdminCommandResult> {
    await delay(adminCommandDelayMs);
    return { outcome: 'Succeeded', exitCode: 0 };
  }

  onConnectionChanged(listener: (state: ConnectionState) => void): () => void {
    listener({ connected: true });
    return () => undefined;
  }

  // 浏览器中没有服务推送
  onServerNotification(): () => void {
    return () => undefined;
  }
}
