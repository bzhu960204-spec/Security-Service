import type { Dayjs } from 'dayjs';
import type { EventSeverityLevel } from '../../api/contracts.gen';
import type { EventsFilter } from '../../hooks/useEvents';

export type TimeRangePreset = 'today' | '7d' | '30d' | 'custom';

export type SeverityFilter = 'all' | 'warning' | 'critical';

/** 界面上的筛选选择；用 toEventsFilter 转为查询条件 */
export interface EventsFilterSelection {
  timeRange: TimeRangePreset;
  /** 仅 timeRange 为 custom 时使用；未选择时不限时间 */
  customRange: readonly [Dayjs, Dayjs] | null;
  /** null 表示全部类别 */
  category: string | null;
  severity: SeverityFilter;
}

export const defaultSelection: EventsFilterSelection = {
  timeRange: '7d',
  customRange: null,
  category: null,
  severity: 'all',
};

export const timeRangeOptions: readonly { value: TimeRangePreset; label: string }[] = [
  { value: 'today', label: '今天' },
  { value: '7d', label: '7 天' },
  { value: '30d', label: '30 天' },
  { value: 'custom', label: '自定义' },
];

export const severityOptions: readonly { value: SeverityFilter; label: string }[] = [
  { value: 'all', label: '全部' },
  { value: 'warning', label: '警告及以上' },
  { value: 'critical', label: '严重' },
];

const minSeverities: Record<SeverityFilter, EventSeverityLevel | null> = {
  all: null,
  warning: 'Warning',
  critical: 'Critical',
};

/**
 * 筛选选择 → 查询条件（UTC ISO 时间）。now 在筛选变化时取一次，
 * 避免每次渲染得到不同的查询键。
 */
export function toEventsFilter(selection: EventsFilterSelection, now: Dayjs): EventsFilter {
  let from: Dayjs | null = null;
  let to: Dayjs | null = null;
  switch (selection.timeRange) {
    case 'today':
      from = now.startOf('day');
      break;
    case '7d':
      from = now.subtract(7, 'day');
      break;
    case '30d':
      from = now.subtract(30, 'day');
      break;
    case 'custom':
      if (selection.customRange) {
        from = selection.customRange[0].startOf('day');
        to = selection.customRange[1].endOf('day');
      }
      break;
  }

  return {
    from: from ? from.toISOString() : null,
    to: to ? to.toISOString() : null,
    category: selection.category,
    minSeverity: minSeverities[selection.severity],
  };
}
