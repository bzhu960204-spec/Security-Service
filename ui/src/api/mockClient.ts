import type { ApiClient } from './client';
import type {
  AdminCommandResult,
  EventPage,
  EventQueryRequest,
  EventSeverityLevel,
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
import type { ConnectionState, DesktopPreferences, ShellInfo } from './shell';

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

type MockEventTemplate = Pick<
  SecurityEventInfo,
  'category' | 'kind' | 'severity' | 'feature' | 'outcome' | 'subject' | 'summary'
>;

const autostartAdded: MockEventTemplate = {
  category: 'autostart',
  kind: 'autostart.added',
  severity: 'Warning',
  feature: 'autostart.guard',
  outcome: 'Observed',
  subject: 'HKCU\\…\\Run: Updater',
  summary: '新增自启动项 Updater',
};

// 没有 activity 类别的模拟事件：选择“行为日志”可以看到空状态
const mockEventTemplates: MockEventTemplate[] = [
  autostartAdded,
  {
    category: 'compliance',
    kind: 'compliance.status_changed',
    severity: 'Info',
    feature: 'compliance.check',
    outcome: 'Observed',
    subject: 'firewall.profiles',
    summary: '防火墙检查结果变为达标',
  },
  {
    category: 'system',
    kind: 'service.started',
    severity: 'Info',
    feature: null,
    outcome: 'Observed',
    subject: null,
    summary: '壁垒服务已启动',
  },
  {
    category: 'defender',
    kind: 'defender.threat_detected',
    severity: 'Critical',
    feature: 'defender.monitor',
    outcome: 'Observed',
    subject: 'Trojan:Win32/Example',
    summary: 'Defender 发现威胁 Trojan:Win32/Example',
  },
  {
    category: 'mutation',
    kind: 'mutation.applied',
    severity: 'Info',
    feature: 'compliance.remediate',
    outcome: 'Simulated',
    subject: 'uac.enabled',
    summary: '只记录模式：没有真正修复 UAC 设置',
  },
  {
    category: 'audit',
    kind: 'admin.setFeatureMode',
    severity: 'Info',
    feature: null,
    outcome: 'Observed',
    subject: 'autostart.guard',
    summary: '管理员把自启动守护的模式改为只记录',
  },
  {
    category: 'system',
    kind: 'safety.ceiling',
    severity: 'Warning',
    feature: null,
    outcome: 'Observed',
    subject: null,
    summary: '环境变量 BULWARK_SAFETY_CEILING 的值无效，已按只记录处理',
  },
  {
    category: 'autostart',
    kind: 'autostart.removed',
    severity: 'Info',
    feature: 'autostart.guard',
    outcome: 'Reverted',
    subject: 'HKLM\\…\\Run: Helper',
    summary: '自启动项 Helper 的变化已撤销',
  },
];

const mockEventCount = 80;
const mockEventSpacingMs = 10.5 * 3_600_000;
const mockEventsBase = Date.now();

// 80 条，相邻两条间隔 10.5 小时（约 35 天），按 id 倒序
const mockEvents: SecurityEventInfo[] = Array.from({ length: mockEventCount }, (_, index) => {
  const id = mockEventCount - index;
  const template = mockEventTemplates[id % mockEventTemplates.length] ?? autostartAdded;
  return {
    ...template,
    id,
    occurredAt: new Date(mockEventsBase - index * mockEventSpacingMs).toISOString(),
    summary: `${template.summary}（模拟数据 ${id}）`,
    correlationId:
      template.category === 'audit' || template.category === 'mutation' ? `c${id}` : null,
  };
});

const severityRank: Record<EventSeverityLevel, number> = { Info: 0, Warning: 1, Critical: 2 };

function matchesEventQuery(item: SecurityEventInfo, request: EventQueryRequest): boolean {
  const occurredAt = Date.parse(item.occurredAt);
  return (
    (request.beforeId === null || item.id < request.beforeId) &&
    (request.category === null || item.category === request.category) &&
    (request.minSeverity === null ||
      severityRank[item.severity] >= severityRank[request.minSeverity]) &&
    (request.from === null || occurredAt >= Date.parse(request.from)) &&
    (request.to === null || occurredAt <= Date.parse(request.to))
  );
}

export class MockApiClient implements ApiClient {
  private readonly startedAt = Date.now();
  private preferences: DesktopPreferences = { notificationsEnabled: true };

  async getShellInfo(): Promise<ShellInfo> {
    await delay();
    return { desktopVersion: '0.1.0-mock', environment: 'Development', connected: true };
  }

  async getPreferences(): Promise<DesktopPreferences> {
    await delay();
    return { ...this.preferences };
  }

  async setPreferences(preferences: DesktopPreferences): Promise<DesktopPreferences> {
    await delay();
    this.preferences = { notificationsEnabled: preferences.notificationsEnabled };
    return { ...this.preferences };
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
    const remaining = mockEvents.filter((item) => matchesEventQuery(item, request));
    const items = remaining.slice(0, request.limit);
    const last = items.at(-1);
    return {
      items,
      nextBeforeId: remaining.length > items.length && last ? last.id : null,
    };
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

  // 浏览器中没有 Desktop 外壳，不会收到跳转请求
  onNavigate(): () => void {
    return () => undefined;
  }
}
