import type { EventOutcomeValue, EventSeverityLevel } from '../../api/contracts.gen';

/** 事件类别（服务端 EventCategories）及中文名，顺序即筛选下拉的顺序 */
export const eventCategories: readonly { value: string; label: string }[] = [
  { value: 'system', label: '系统' },
  { value: 'audit', label: '审计' },
  { value: 'mutation', label: '改动' },
  { value: 'defender', label: '病毒查杀' },
  { value: 'compliance', label: '合规' },
  { value: 'autostart', label: '启动项' },
  { value: 'activity', label: '行为日志' },
];

/** 未知类别（较新的服务端）原样显示 */
export function categoryLabel(category: string): string {
  return eventCategories.find((item) => item.value === category)?.label ?? category;
}

export const outcomeLabels: Record<EventOutcomeValue, string> = {
  Observed: '观察到',
  Allowed: '已允许',
  Blocked: '已拦截',
  Simulated: '只记录',
  Reverted: '已撤销',
  Failed: '失败',
};

export const severityLabels: Record<EventSeverityLevel, string> = {
  Info: '信息',
  Warning: '警告',
  Critical: '严重',
};

/** Ant Design Tag 的预设颜色 */
export const severityColors: Record<EventSeverityLevel, string> = {
  Info: 'processing',
  Warning: 'warning',
  Critical: 'error',
};
