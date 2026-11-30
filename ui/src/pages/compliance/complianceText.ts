import dayjs from 'dayjs';
import type {
  ComplianceCategoryValue,
  ComplianceCheckInfo,
  ComplianceSeverityValue,
  ComplianceStatusValue,
} from '../../api/contracts.gen';

/** 列表中类别的固定顺序 */
export const categoryOrder: readonly ComplianceCategoryValue[] = [
  'Antivirus',
  'Firewall',
  'Encryption',
  'Updates',
  'Accounts',
  'BootSecurity',
  'Hardening',
];

export const categoryLabels: Record<ComplianceCategoryValue, string> = {
  Antivirus: '防病毒',
  Firewall: '防火墙',
  Encryption: '加密',
  Updates: '系统更新',
  Accounts: '账户',
  BootSecurity: '启动安全',
  Hardening: '系统加固',
};

/** 统计条的顺序 */
export const statusOrder: readonly ComplianceStatusValue[] = [
  'Pass',
  'Warning',
  'Fail',
  'NotApplicable',
  'Unknown',
];

export const statusLabels: Record<ComplianceStatusValue, string> = {
  Pass: '达标',
  Warning: '注意',
  Fail: '不达标',
  NotApplicable: '不适用',
  Unknown: '未知',
};

export const statusColors: Record<ComplianceStatusValue, string> = {
  Pass: '#52c41a',
  Warning: '#fa8c16',
  Fail: '#f5222d',
  NotApplicable: '#bfbfbf',
  Unknown: '#bfbfbf',
};

export const severityLabels: Record<ComplianceSeverityValue, string> = {
  High: '高',
  Medium: '中',
  Low: '低',
};

export const severityColors: Record<ComplianceSeverityValue, string> = {
  High: 'red',
  Medium: 'orange',
  Low: 'blue',
};

/** 服务端判定为不达标（Fail）或需要注意（Warning）的项 */
export function needsAttention(status: ComplianceStatusValue): boolean {
  return status === 'Fail' || status === 'Warning';
}

function statusRank(status: ComplianceStatusValue): number {
  switch (status) {
    case 'Fail':
      return 0;
    case 'Warning':
      return 1;
    default:
      return 2;
  }
}

export interface ComplianceGroup {
  category: ComplianceCategoryValue;
  checks: ComplianceCheckInfo[];
}

/** 按类别分组（固定顺序，跳过空组）；组内 Fail、Warning 在前，其余保持服务端顺序。 */
export function groupChecks(checks: readonly ComplianceCheckInfo[]): ComplianceGroup[] {
  return categoryOrder
    .map((category) => ({
      category,
      checks: checks
        .map((check, index) => ({ check, index }))
        .filter(({ check }) => check.category === category)
        .sort(
          (a, b) => statusRank(a.check.status) - statusRank(b.check.status) || a.index - b.index,
        )
        .map(({ check }) => check),
    }))
    .filter((group) => group.checks.length > 0);
}

export function countByStatus(
  checks: readonly ComplianceCheckInfo[],
): Record<ComplianceStatusValue, number> {
  const counts: Record<ComplianceStatusValue, number> = {
    Pass: 0,
    Warning: 0,
    Fail: 0,
    NotApplicable: 0,
    Unknown: 0,
  };
  for (const check of checks) {
    counts[check.status] += 1;
  }
  return counts;
}

/** 顶部总体状态的文字。overall 来自服务端，这里只描述，不重新计算。 */
export function overallTitle(
  overall: ComplianceStatusValue,
  counts: Record<ComplianceStatusValue, number>,
): string {
  switch (overall) {
    case 'Fail':
      return `有 ${counts.Fail} 项不达标`;
    case 'Warning':
      return `有 ${counts.Fail + counts.Warning} 项需要注意`;
    default:
      return '全部达标';
  }
}

/** “刚刚 / n 分钟前 / n 小时前 / n 天前”；超过 30 天显示日期。 */
export function formatRelativeTime(iso: string, nowMs: number): string {
  const time = Date.parse(iso);
  if (Number.isNaN(time)) {
    return '—';
  }

  const minutes = Math.floor((nowMs - time) / 60_000);
  if (minutes < 1) {
    return '刚刚';
  }
  if (minutes < 60) {
    return `${minutes} 分钟前`;
  }
  const hours = Math.floor(minutes / 60);
  if (hours < 24) {
    return `${hours} 小时前`;
  }
  const days = Math.floor(hours / 24);
  if (days <= 30) {
    return `${days} 天前`;
  }
  return dayjs(time).format('YYYY-MM-DD');
}
