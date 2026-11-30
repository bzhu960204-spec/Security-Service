import { Card, Tabs } from 'antd';
import { createElement } from 'react';
import { eventsTabs } from './eventsTabs';

const tabItems = eventsTabs.map((tab) => ({
  key: tab.key,
  label: tab.label,
  children: createElement(tab.component),
}));

/** 日志报表（/events）：标签页定义见 eventsTabs.ts。 */
export function EventsPage() {
  return (
    <Card title="日志报表">
      <Tabs items={tabItems} />
    </Card>
  );
}
