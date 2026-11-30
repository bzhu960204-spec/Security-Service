import type { ComponentType } from 'react';
import { SecurityEventsTab } from './SecurityEventsTab';

export interface EventsTab {
  key: string;
  label: string;
  component: ComponentType;
}

/** “日志报表”页面的标签页；T1.11 在这里追加“行为日志” */
export const eventsTabs: readonly EventsTab[] = [
  { key: 'security', label: '安全事件', component: SecurityEventsTab },
];
