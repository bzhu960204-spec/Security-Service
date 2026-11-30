import {
  CloseCircleOutlined,
  ExclamationCircleOutlined,
  InfoCircleOutlined,
} from '@ant-design/icons';
import {
  Alert,
  Button,
  Checkbox,
  DatePicker,
  Radio,
  Select,
  Space,
  Table,
  Tag,
  Typography,
} from 'antd';
import type { ColumnsType } from 'antd/es/table';
import dayjs, { type Dayjs } from 'dayjs';
import { useRef, useState, type ReactNode, type UIEvent } from 'react';
import type { EventSeverityLevel, SecurityEventInfo } from '../../api/contracts.gen';
import { ApiError } from '../../api/errors';
import { useEvents, useEventsAppended, type EventsFilter } from '../../hooks/useEvents';
import {
  defaultSelection,
  severityOptions,
  timeRangeOptions,
  toEventsFilter,
  type EventsFilterSelection,
  type SeverityFilter,
  type TimeRangePreset,
} from './eventFilter';
import {
  categoryLabel,
  eventCategories,
  outcomeLabels,
  severityColors,
  severityLabels,
} from './eventsText';

// 距离底部不足这么多像素时加载下一页
const loadMoreThresholdPx = 200;

const severityIcons: Record<EventSeverityLevel, ReactNode> = {
  Info: <InfoCircleOutlined />,
  Warning: <ExclamationCircleOutlined />,
  Critical: <CloseCircleOutlined />,
};

const baseColumns: ColumnsType<SecurityEventInfo> = [
  {
    title: '时间',
    dataIndex: 'occurredAt',
    key: 'occurredAt',
    width: 170,
    render: (occurredAt: string) => dayjs(occurredAt).format('YYYY-MM-DD HH:mm:ss'),
  },
  {
    title: '严重级别',
    dataIndex: 'severity',
    key: 'severity',
    width: 100,
    render: (severity: EventSeverityLevel) => (
      <Tag icon={severityIcons[severity]} color={severityColors[severity]}>
        {severityLabels[severity]}
      </Tag>
    ),
  },
  {
    title: '类别',
    dataIndex: 'category',
    key: 'category',
    width: 100,
    render: (category: string) => categoryLabel(category),
  },
  { title: '摘要', dataIndex: 'summary', key: 'summary' },
  {
    title: '处理结果',
    key: 'outcome',
    width: 100,
    render: (_, item) => outcomeLabels[item.outcome],
  },
];

const correlationColumn: ColumnsType<SecurityEventInfo>[number] = {
  title: '关联 ID',
  dataIndex: 'correlationId',
  key: 'correlationId',
  width: 140,
  render: (correlationId: string | null) =>
    correlationId ? <Typography.Text copyable>{correlationId}</Typography.Text> : '—',
};

interface FilterState {
  selection: EventsFilterSelection;
  filter: EventsFilter;
}

function resolve(selection: EventsFilterSelection): FilterState {
  return { selection, filter: toEventsFilter(selection, dayjs()) };
}

/** “安全事件”标签页：筛选、无限滚动、新事件提示。 */
export function SecurityEventsTab() {
  const [state, setState] = useState<FilterState>(() => resolve(defaultSelection));
  const [showCorrelation, setShowCorrelation] = useState(false);
  const [hasNew, setHasNew] = useState(false);
  const scrollRef = useRef<HTMLDivElement>(null);
  const events = useEvents(state.filter);

  // 刷新由 api/notifications.ts 统一处理（使 ['events'] 失效 → 重新查询第一页），这里只给提示
  useEventsAppended(() => setHasNew(true));

  const update = (patch: Partial<EventsFilterSelection>) => {
    setState((previous) => resolve({ ...previous.selection, ...patch }));
  };

  const loadMoreIfNearBottom = (event: UIEvent<HTMLDivElement>) => {
    const target = event.currentTarget;
    if (
      target.scrollHeight - target.scrollTop - target.clientHeight < loadMoreThresholdPx &&
      events.hasNextPage &&
      !events.isFetchingNextPage
    ) {
      void events.fetchNextPage();
    }
  };

  const backToTop = () => {
    setHasNew(false);
    scrollRef.current?.scrollTo({ top: 0 });
  };

  const { selection } = state;
  const columns = showCorrelation ? [...baseColumns, correlationColumn] : baseColumns;

  let content;
  if (events.isError) {
    const error = events.error;
    content = (
      <Alert
        type="error"
        showIcon
        message={error instanceof ApiError ? error.message : '无法读取安全事件'}
      />
    );
  } else {
    const items = events.data?.pages.flatMap((page) => page.items) ?? [];
    content = (
      <div
        ref={scrollRef}
        data-testid="events-scroll"
        onScroll={loadMoreIfNearBottom}
        style={{ maxHeight: 'calc(100vh - 300px)', minHeight: 200, overflowY: 'auto' }}
      >
        <Table
          rowKey="id"
          columns={columns}
          dataSource={items}
          loading={events.isPending}
          pagination={false}
          size="small"
          locale={{ emptyText: '暂无事件' }}
        />
        {events.hasNextPage && (
          <div style={{ textAlign: 'center', padding: 12 }}>
            <Button onClick={() => void events.fetchNextPage()} loading={events.isFetchingNextPage}>
              加载更多
            </Button>
          </div>
        )}
      </div>
    );
  }

  return (
    <Space orientation="vertical" size="middle" style={{ width: '100%' }}>
      <Space wrap>
        <Radio.Group
          aria-label="时间范围"
          optionType="button"
          value={selection.timeRange}
          options={timeRangeOptions.map((option) => ({ ...option }))}
          onChange={(e) => update({ timeRange: e.target.value as TimeRangePreset })}
        />
        {selection.timeRange === 'custom' && (
          <DatePicker.RangePicker
            value={selection.customRange ? [...selection.customRange] : null}
            onChange={(range) => {
              const [start, end] = range ?? [];
              update({ customRange: start && end ? ([start, end] as [Dayjs, Dayjs]) : null });
            }}
          />
        )}
        <Select
          aria-label="类别"
          style={{ width: 140 }}
          placeholder="全部类别"
          allowClear
          value={selection.category ?? undefined}
          options={eventCategories.map((option) => ({ ...option }))}
          onChange={(value: string | undefined) => update({ category: value ?? null })}
        />
        <Select
          aria-label="最低严重级别"
          style={{ width: 140 }}
          value={selection.severity}
          options={severityOptions.map((option) => ({ ...option }))}
          onChange={(value: SeverityFilter) => update({ severity: value })}
        />
        <Checkbox checked={showCorrelation} onChange={(e) => setShowCorrelation(e.target.checked)}>
          显示关联 ID
        </Checkbox>
      </Space>
      {hasNew && (
        <Alert
          type="info"
          showIcon
          message="有新事件"
          closable
          onClose={() => setHasNew(false)}
          action={
            <Button size="small" type="link" onClick={backToTop}>
              回到顶部
            </Button>
          }
        />
      )}
      {content}
    </Space>
  );
}
