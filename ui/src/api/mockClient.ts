import type { ApiClient } from './client';
import {
  RpcErrorCodes,
  type AdminCommandRequest,
  type ActivityQuery,
  type AdminCommandResult,
  type ComplianceCategoryValue,
  type ComplianceCheckInfo,
  type ComplianceReportInfo,
  type ComplianceSeverityValue,
  type ComplianceStatusValue,
  type EventPage,
  type EventQueryRequest,
  type EventSeverityLevel,
  type EventStats,
  type EventStatsRequest,
  type FeatureInfo,
  type MutationInfo,
  type MutationKindValue,
  type MutationPage,
  type MutationQueryRequest,
  type MutationStatusValue,
  type NetworkActivityInfo,
  type NetworkActivityPage,
  type ProcessActivityInfo,
  type ProcessActivityPage,
  type SafetyStatus,
  type SecurityEventInfo,
  type ServerInfo,
  type BootPerformanceInfo,
  type BootPerformanceRequest,
  type BootRecordInfo,
  type DefenderOperationInfo,
  type DefenderOperationKind,
  type DefenderStatusInfo,
  type DefenderThreatInfo,
  type MutationResult,
  type StartDefenderScanRequest,
  type SysmonStatusInfo,
} from './contracts.gen';
import { ApiError } from './errors';
import type { ConnectionState, DesktopPreferences, ShellInfo } from './shell';

/** data：各类数据齐全；empty：从未运行过合规检查等“空”状态。浏览器中用 ?mock=empty 切换。 */
export type MockScenario = 'data' | 'empty';

const mockDelayMs = 200;
const adminCommandDelayMs = 800;
const complianceCheckDelayMs = 800;
// 与服务端相同：两次按需检查之间至少间隔 30 秒（T1.20）
const complianceRateLimitMs = 30_000;
// 模拟的扫描 / 病毒库更新持续 5 秒
const defenderOperationMs = 5_000;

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

function check(
  id: string,
  title: string,
  category: ComplianceCategoryValue,
  severity: ComplianceSeverityValue,
  status: ComplianceStatusValue,
  detail: string,
  recommendation: string | null = null,
  remediationId: string | null = null,
): ComplianceCheckInfo {
  return { id, title, category, severity, status, detail, recommendation, remediationId };
}

// 20 项：14 项达标、3 项注意（含家庭版加密）、2 项不达标（实时保护、防火墙公用配置文件）、1 项未知
const mockComplianceChecks: ComplianceCheckInfo[] = [
  check(
    'defender.active',
    'Defender 防病毒处于活动状态',
    'Antivirus',
    'High',
    'Pass',
    'Defender 正在作为主防护运行',
  ),
  check(
    'defender.realtime',
    '实时保护',
    'Antivirus',
    'High',
    'Fail',
    '实时保护已关闭（模拟数据）',
    '在“Windows 安全中心 > 病毒和威胁防护”中开启实时保护',
  ),
  check(
    'defender.signatures',
    '病毒库新鲜度',
    'Antivirus',
    'High',
    'Pass',
    '病毒库在 1 天内更新过',
  ),
  check('defender.tamper', '防篡改保护', 'Antivirus', 'Medium', 'Pass', '防篡改保护已开启'),
  check('defender.pua', '阻止潜在不需要的应用', 'Antivirus', 'Medium', 'Pass', '已开启'),
  check('defender.cloud', '云保护', 'Antivirus', 'Low', 'Pass', '云保护已开启'),
  check(
    'defender.quick-scan',
    '最近的快速扫描',
    'Antivirus',
    'Low',
    'Warning',
    '最近一次快速扫描在 12 天前',
    '建议每周至少运行一次快速扫描',
  ),
  check(
    'firewall.profiles',
    '防火墙（域 / 专用 / 公用）',
    'Firewall',
    'High',
    'Fail',
    '公用配置文件的防火墙已关闭',
    '开启全部防火墙配置文件',
    'firewall.enable-profiles',
  ),
  check(
    'encryption.system-drive',
    '系统盘加密',
    'Encryption',
    'High',
    'Warning',
    '系统盘未加密（家庭版）',
    '家庭版可在设置中开启设备加密，需要硬件支持',
  ),
  check(
    'updates.recent',
    '最近安装的系统更新',
    'Updates',
    'High',
    'Pass',
    '最近一次更新安装于 9 天前（依据已安装更新的记录，可能比实际滞后）',
  ),
  check(
    'updates.service',
    'Windows 更新服务未被禁用',
    'Updates',
    'Medium',
    'Pass',
    '启动类型：手动',
  ),
  check(
    'accounts.daily-standard',
    '日常账号不是管理员',
    'Accounts',
    'High',
    'Pass',
    '当前账号是标准用户',
  ),
  check(
    'accounts.builtin-admin',
    '内置 Administrator 已禁用',
    'Accounts',
    'Medium',
    'Pass',
    '已禁用',
  ),
  check('accounts.guest', '来宾账户已禁用', 'Accounts', 'Medium', 'Pass', '已禁用'),
  check(
    'boot.secure-boot',
    '安全启动',
    'BootSecurity',
    'Medium',
    'Unknown',
    '无法读取安全启动状态（模拟数据）',
  ),
  check(
    'hardening.uac',
    '用户账户控制（UAC）',
    'Hardening',
    'High',
    'Pass',
    'UAC 已开启，使用默认提示级别',
  ),
  check(
    'hardening.smartscreen',
    'SmartScreen',
    'Hardening',
    'Medium',
    'Pass',
    'SmartScreen 已开启',
  ),
  check(
    'hardening.autorun',
    '禁止所有驱动器自动运行',
    'Hardening',
    'Low',
    'Pass',
    '所有驱动器的自动运行已禁用',
  ),
  check('hardening.smb1', 'SMBv1 已关闭', 'Hardening', 'Medium', 'Pass', 'SMBv1 已关闭'),
  check(
    'hardening.remote-desktop',
    '远程桌面已关闭',
    'Hardening',
    'Low',
    'Warning',
    '远程桌面已开启',
    '如不需要远程连接，建议关闭',
  ),
];

function mockComplianceReport(collectedAt: string): ComplianceReportInfo {
  return {
    collectedAt,
    overall: 'Fail',
    checks: mockComplianceChecks.map((item) => ({ ...item })),
  };
}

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

const hourMs = 3_600_000;
const dayMs = 24 * hourMs;

// data：病毒库 1 天前更新，有快速 / 全盘扫描记录；empty：从未扫描过
function mockDefenderStatus(scenario: MockScenario, startedAt: number): DefenderStatusInfo {
  const ago = (ms: number) => new Date(startedAt - ms).toISOString();
  return {
    available: true,
    unavailableReason: null,
    amRunningMode: 'Normal',
    antivirusEnabled: true,
    realTimeProtectionEnabled: true,
    behaviorMonitorEnabled: true,
    isTamperProtected: true,
    engineVersion: '1.1.24090.11',
    signatureVersion: '1.421.123.0',
    signatureLastUpdated: ago(dayMs),
    quickScanEndTime: scenario === 'empty' ? null : ago(2 * dayMs),
    fullScanEndTime: scenario === 'empty' ? null : ago(20 * dayMs),
    currentScan: null,
    currentUpdate: null,
  };
}

// 一条已清除、一条仍活动
function mockDefenderThreats(startedAt: number): DefenderThreatInfo[] {
  return [
    {
      threatId: 2147735505,
      threatName: 'Trojan:Win32/Wacatac.B!ml',
      severityId: 4,
      detectedAt: new Date(startedAt - 3 * hourMs).toISOString(),
      actionTaken: null,
      isActive: true,
    },
    {
      threatId: 2147519003,
      threatName: 'Virus:DOS/EICAR_Test_File',
      severityId: 5,
      detectedAt: new Date(startedAt - 6 * dayMs).toISOString(),
      actionTaken: '已隔离',
      isActive: false,
    },
  ];
}

function mockOperation(operation: DefenderOperationKind): DefenderOperationInfo {
  return { operation, startedAt: new Date().toISOString() };
}

const sysmonConfigPath = 'C:\\Program Files\\Bulwark\\sysmon\\bulwark-sysmon.xml';

function mockSysmonStatus(scenario: MockScenario): SysmonStatusInfo {
  const commands = {
    recommendedConfigPath: sysmonConfigPath,
    installCommand: `Sysmon64.exe -accepteula -i "${sysmonConfigPath}"`,
    updateConfigCommand: `Sysmon64.exe -c "${sysmonConfigPath}"`,
  };
  return scenario === 'empty'
    ? { state: 'NotInstalled', version: null, config: 'Unknown', ...commands }
    : { state: 'Running', version: '15.15', config: 'Recommended', ...commands };
}

const activityCount = 50;
const activitySpacingMs = 7 * 60_000;
const activityBase = Date.now();
const mockUserName = 'DESKTOP-MOCK\\bob';

const notepad = {
  image: 'C:\\Windows\\System32\\notepad.exe',
  company: 'Microsoft Corporation',
  description: '记事本',
};

const mockPrograms: readonly {
  image: string;
  company: string | null;
  description: string | null;
}[] = [
  notepad,
  {
    image: 'C:\\Program Files\\Mozilla Firefox\\firefox.exe',
    company: 'Mozilla Corporation',
    description: 'Firefox',
  },
  {
    image: 'C:\\Windows\\System32\\cmd.exe',
    company: 'Microsoft Corporation',
    description: '命令处理程序',
  },
  {
    image: 'C:\\Users\\bob\\AppData\\Local\\Programs\\Code\\Code.exe',
    company: 'Microsoft Corporation',
    description: 'Visual Studio Code',
  },
  { image: 'C:\\Tools\\100%_backup\\backup.exe', company: null, description: null },
];

// 50 条（按 id 倒序），相邻两条间隔 7 分钟；其中 3 条（id 能被 16 整除）是其他用户的进程，命令行被隐藏
const mockProcessActivity: ProcessActivityInfo[] = Array.from(
  { length: activityCount },
  (_, index) => {
    const id = activityCount - index;
    const program = mockPrograms[id % mockPrograms.length] ?? notepad;
    const redacted = id % 16 === 0;
    return {
      id,
      occurredAt: new Date(activityBase - index * activitySpacingMs).toISOString(),
      processId: 4000 + id,
      image: program.image,
      commandLine: redacted ? null : `"${program.image}" --mock ${id}`,
      commandLineRedacted: redacted,
      userName: redacted ? 'DESKTOP-MOCK\\alice' : mockUserName,
      integrityLevel: 'Medium',
      company: program.company,
      description: program.description,
      parentImage: 'C:\\Windows\\explorer.exe',
    };
  },
);

// 50 条（按 id 倒序）；每 5 条中有 1 条入站 UDP，其余为本机发起的 TCP；部分有主机名
const mockNetworkActivity: NetworkActivityInfo[] = Array.from(
  { length: activityCount },
  (_, index) => {
    const id = activityCount - index;
    const program = mockPrograms[id % mockPrograms.length] ?? notepad;
    const inbound = id % 5 === 0;
    return {
      id,
      occurredAt: new Date(activityBase - index * activitySpacingMs - 30_000).toISOString(),
      processId: 4000 + id,
      image: program.image,
      userName: mockUserName,
      protocol: inbound ? 'udp' : 'tcp',
      initiated: !inbound,
      destinationIp: inbound ? '192.168.1.20' : `203.0.113.${id}`,
      destinationHostname: id % 3 === 0 ? 'www.example.com' : null,
      destinationPort: inbound ? 5353 : 443,
    };
  },
);

function matchesActivityQuery(
  item: { id: number; occurredAt: string; image: string },
  query: ActivityQuery,
): boolean {
  const occurredAt = Date.parse(item.occurredAt);
  const search = query.imageContains?.toLowerCase() ?? '';
  return (
    (query.beforeId === null || item.id < query.beforeId) &&
    (query.from === null || occurredAt >= Date.parse(query.from)) &&
    (query.to === null || occurredAt <= Date.parse(query.to)) &&
    (search === '' || item.image.toLowerCase().includes(search))
  );
}

function pageOf<T extends { id: number; occurredAt: string; image: string }>(
  source: readonly T[],
  query: ActivityQuery,
): { items: T[]; nextBeforeId: number | null } {
  const remaining = source.filter((item) => matchesActivityQuery(item, query));
  const items = remaining.slice(0, query.limit);
  const last = items.at(-1);
  return { items, nextBeforeId: remaining.length > items.length && last ? last.id : null };
}

export class MockApiClient implements ApiClient {
  private readonly startedAt = Date.now();
  private readonly scenario: MockScenario;
  private complianceReport: ComplianceReportInfo | null;
  private lastComplianceRunAt: number | null = null;
  private readonly defenderStatus: DefenderStatusInfo;
  private readonly defenderThreats: DefenderThreatInfo[];

  constructor(scenario: MockScenario = 'data') {
    this.scenario = scenario;
    this.complianceReport =
      scenario === 'empty'
        ? null
        : mockComplianceReport(new Date(this.startedAt - 25 * 60_000).toISOString());
    this.defenderStatus = mockDefenderStatus(scenario, this.startedAt);
    this.defenderThreats = scenario === 'empty' ? [] : mockDefenderThreats(this.startedAt);
  }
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

  async getComplianceReport(): Promise<ComplianceReportInfo | null> {
    await delay();
    return this.complianceReport;
  }

  async runComplianceCheck(): Promise<ComplianceReportInfo> {
    const now = Date.now();
    if (
      this.lastComplianceRunAt !== null &&
      now - this.lastComplianceRunAt < complianceRateLimitMs
    ) {
      await delay();
      throw new ApiError(RpcErrorCodes.RateLimited, '请求过于频繁，请稍后再试。', null);
    }
    this.lastComplianceRunAt = now;
    await delay(complianceCheckDelayMs);
    const report = mockComplianceReport(new Date().toISOString());
    this.complianceReport = report;
    return report;
  }

  async getBootPerformance(request: BootPerformanceRequest): Promise<BootPerformanceInfo> {
    await delay();
    return { available: true, unavailableReason: null, boots: mockBoots.slice(0, request.count) };
  }

  async getSysmonStatus(): Promise<SysmonStatusInfo> {
    await delay();
    return mockSysmonStatus(this.scenario);
  }

  async queryProcessActivity(query: ActivityQuery): Promise<ProcessActivityPage> {
    await delay();
    return pageOf(this.scenario === 'empty' ? [] : mockProcessActivity, query);
  }

  async queryNetworkActivity(query: ActivityQuery): Promise<NetworkActivityPage> {
    await delay();
    return pageOf(this.scenario === 'empty' ? [] : mockNetworkActivity, query);
  }

  async getDefenderStatus(): Promise<DefenderStatusInfo> {
    await delay();
    const now = Date.now();
    const status = this.defenderStatus;
    // 模拟的操作 5 秒后结束：扫描结束时记录扫描时间，更新结束时记录病毒库时间
    if (
      status.currentScan &&
      now - Date.parse(status.currentScan.startedAt) >= defenderOperationMs
    ) {
      const finishedAt = new Date(now).toISOString();
      if (status.currentScan.operation === 'FullScan') {
        status.fullScanEndTime = finishedAt;
      } else {
        status.quickScanEndTime = finishedAt;
      }
      status.currentScan = null;
    }
    if (
      status.currentUpdate &&
      now - Date.parse(status.currentUpdate.startedAt) >= defenderOperationMs
    ) {
      status.signatureLastUpdated = new Date(now).toISOString();
      status.currentUpdate = null;
    }
    return {
      ...status,
      currentScan: status.currentScan ? { ...status.currentScan } : null,
      currentUpdate: status.currentUpdate ? { ...status.currentUpdate } : null,
    };
  }

  async getDefenderThreats(): Promise<DefenderThreatInfo[]> {
    await delay();
    return this.defenderThreats.map((item) => ({ ...item }));
  }

  async startDefenderScan(request: StartDefenderScanRequest): Promise<MutationResult> {
    await this.getDefenderStatus();
    if (this.defenderStatus.currentScan) {
      throw new ApiError(RpcErrorCodes.Conflict, '已有扫描正在进行，请等扫描结束后再试。', null);
    }
    const operation: DefenderOperationKind = request.kind === 'Full' ? 'FullScan' : 'QuickScan';
    this.defenderStatus.currentScan = mockOperation(operation);
    return { disposition: 'Applied', mutationId: null, message: '已开始扫描' };
  }

  async updateDefenderSignatures(): Promise<MutationResult> {
    await this.getDefenderStatus();
    if (this.defenderStatus.currentUpdate) {
      throw new ApiError(RpcErrorCodes.Conflict, '病毒库正在更新，请等更新结束后再试。', null);
    }
    this.defenderStatus.currentUpdate = mockOperation('SignatureUpdate');
    return { disposition: 'Applied', mutationId: null, message: '已开始更新病毒库' };
  }

  // 模拟实现不弹 UAC，固定返回成功；自定义扫描同样模拟 5 秒的扫描
  async runAdminCommand(request: AdminCommandRequest): Promise<AdminCommandResult> {
    await delay(adminCommandDelayMs);
    if (request.command === 'DefenderCustomScan' && !this.defenderStatus.currentScan) {
      this.defenderStatus.currentScan = mockOperation('CustomScan');
    }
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
