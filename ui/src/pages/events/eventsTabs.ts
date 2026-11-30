import type { ComponentType } from 'react';
import { ActivityTab } from './ActivityTab';
import { SecurityEventsTab } from './SecurityEventsTab';

export interface EventsTab {
  key: string;
  label: string;
  component: ComponentType;
}

/** “日志报表”页面的标签页 */
export const eventsTabs: readonly EventsTab[] = [
  { key: 'security', label: '安全事件', component: SecurityEventsTab },
  { key: 'activity', label: '行为日志', component: ActivityTab },
];
