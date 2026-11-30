import {
  Alert,
  Button,
  DatePicker,
  Input,
  Radio,
  Segmented,
  Space,
  Table,
  Tooltip,
  Typography,
} from 'antd';
import type { ColumnsType } from 'antd/es/table';
import dayjs, { type Dayjs } from 'dayjs';
import { useEffect, useRef, useState, type UIEvent } from 'react';
import type { NetworkActivityInfo, ProcessActivityInfo } from '../../api/contracts.gen';
import { ApiError } from '../../api/errors';
import {
  useNetworkActivity,
  useProcessActivity,
  useSysmonStatus,
  type ActivityFilter,
} from '../../hooks/useActivity';
import {
  activityViewOptions,
  destinationLabel,
  directionLabel,
  fileName,
  redactedCommandLineText,
  searchDebounceMs,
  type ActivityView,
} from './activityText';
import {
  defaultSelection,
  timeRangeOptions,
  toEventsFilter,
  type TimeRangePreset,
} from './eventFilter';
import { SysmonStatusAlert } from './SysmonStatusAlert';

// 距离底部不足这么多像素时加载下一页
const loadMoreThresholdPx = 200;

const timeColumn = {
  title: '时间',
  dataIndex: 'occurredAt',
  key: 'occurredAt',
  width: 170,
  render: (occurredAt: string) => dayjs(occurredAt).format('YYYY-MM-DD HH:mm:ss'),
};

function ImageName({ path }: { path: string | null }) {
  if (!path) {
    return <>—</>;
  }
  return (
    <Tooltip title={path}>
      <span>{fileName(path)}</span>
    </Tooltip>
  );
}

const processColumns: ColumnsType<ProcessActivityInfo> = [
  timeColumn,
  {
    title: '进程',
    dataIndex: 'image',
    key: 'image',
    width: 180,
    render: (image: string) => <ImageName path={image} />,
  },
  {
    title: '父进程',
    dataIndex: 'parentImage',
    key: 'parentImage',
    width: 160,
    render: (parentImage: string | null) => <ImageName path={parentImage} />,
  },
  {
    title: '用户',
    dataIndex: 'userName',
    key: 'userName',
    width: 160,
    render: (userName: string | null) => userName ?? '—',
  },
  {
    title: '命令行',
    key: 'commandLine',
    ellipsis: true,
    render: (_, item) =>
      item.commandLineRedacted ? (
        <Typography.Text type="secondary">{redactedCommandLineText}</Typography.Text>
      ) : (
        (item.commandLine ?? '—')
      ),
  },
  {
    title: '公司 / 描述',
    key: 'company',
    width: 200,
    render: (_, item) => [item.company, item.description].filter(Boolean).join(' / ') || '—',
  },
];

const networkColumns: ColumnsType<NetworkActivityInfo> = [
  timeColumn,
  {
    title: '进程',
    dataIndex: 'image',
    key: 'image',
    render: (image: string) => <ImageName path={image} />,
  },
  {
    title: '协议',
    dataIndex: 'protocol',
    key: 'protocol',
    width: 80,
    render: (protocol: string) => protocol.toUpperCase(),
  },
  {
    title: '方向',
    dataIndex: 'initiated',
    key: 'initiated',
    width: 100,
    render: (initiated: boolean) => directionLabel(initiated),
  },
  {
    title: '目标',
    key: 'destination',
    render: (_, item) => destinationLabel(item.destinationIp, item.destinationHostname),
  },
  { title: '端口', dataIndex: 'destinationPort', key: 'destinationPort', width: 90 },
];

interface TimeSelection {
  timeRange: TimeRangePreset;
  customRange: readonly [Dayjs, Dayjs] | null;
}

function toTimeFilter(selection: TimeSelection): Pick<ActivityFilter, 'from' | 'to'> {
  const { from, to } = toEventsFilter({ ...defaultSelection, ...selection }, dayjs());
  return { from, to };
}

function useDebouncedValue<T>(value: T, delayMs: number): T {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const timer = setTimeout(() => setDebounced(value), delayMs);
    return () => clearTimeout(timer);
  }, [value, delayMs]);
  return debounced;
}

const initialTime: TimeSelection = { timeRange: 'today', customRange: null };

/** “行为日志”标签页（T1.11）：Sysmon 状态、进程启动 / 网络连接两个子视图、时间范围与镜像路径搜索、无限滚动。 */
export function ActivityTab() {
  const [view, setView] = useState<ActivityView>('process');
  const [time, setTime] = useState(() => ({
    selection: initialTime,
    filter: toTimeFilter(initialTime),
  }));
  const [search, setSearch] = useState('');
  const debouncedSearch = useDebouncedValue(search.trim(), searchDebounceMs);
  const scrollRef = useRef<HTMLDivElement>(null);

  const filter: ActivityFilter = {
    ...time.filter,
    imageContains: debouncedSearch === '' ? null : debouncedSearch,
  };
  const status = useSysmonStatus();
  const processes = useProcessActivity(filter, view === 'process');
  const connections = useNetworkActivity(filter, view === 'network');
  const active = view === 'process' ? processes : connections;

  const updateTime = (patch: Partial<TimeSelection>) => {
    setTime((previous) => {
      const selection = { ...previous.selection, ...patch };
      return { selection, filter: toTimeFilter(selection) };
    });
  };

  const loadMoreIfNearBottom = (event: UIEvent<HTMLDivElement>) => {
    const target = event.currentTarget;
    if (
      target.scrollHeight - target.scrollTop - target.clientHeight < loadMoreThresholdPx &&
      active.hasNextPage &&
      !active.isFetchingNextPage
    ) {
      void active.fetchNextPage();
    }
  };

  let content;
  if (active.isError) {
    const error = active.error;
    content = (
      <Alert
        type="error"
        showIcon
        message={error instanceof ApiError ? error.message : '无法读取行为日志'}
      />
    );
  } else {
    content = (
      <div
        ref={scrollRef}
        data-testid="activity-scroll"
        onScroll={loadMoreIfNearBottom}
        style={{ maxHeight: 'calc(100vh - 360px)', minHeight: 200, overflowY: 'auto' }}
      >
        {view === 'process' ? (
          <Table
            rowKey="id"
            columns={processColumns}
            dataSource={processes.data?.pages.flatMap((page) => page.items) ?? []}
            loading={processes.isPending}
            pagination={false}
            size="small"
            locale={{ emptyText: '暂无进程启动记录' }}
          />
        ) : (
          <Table
            rowKey="id"
            columns={networkColumns}
            dataSource={connections.data?.pages.flatMap((page) => page.items) ?? []}
            loading={connections.isPending}
            pagination={false}
            size="small"
            locale={{ emptyText: '暂无网络连接记录' }}
          />
        )}
        {active.hasNextPage && (
          <div style={{ textAlign: 'center', padding: 12 }}>
            <Button onClick={() => void active.fetchNextPage()} loading={active.isFetchingNextPage}>
              加载更多
            </Button>
          </div>
        )}
      </div>
    );
  }

  return (
    <Space orientation="vertical" size="middle" style={{ width: '100%' }}>
      {status.isError ? (
        <Alert type="error" showIcon message="无法读取 Sysmon 状态" />
      ) : (
        status.data && <SysmonStatusAlert status={status.data} />
      )}
      <Space wrap>
        <Segmented
          aria-label="子视图"
          value={view}
          options={activityViewOptions.map((option) => ({ ...option }))}
          onChange={(value) => {
            setView(value);
            if (scrollRef.current) {
              scrollRef.current.scrollTop = 0;
            }
          }}
        />
        <Radio.Group
          aria-label="时间范围"
          optionType="button"
          value={time.selection.timeRange}
          options={timeRangeOptions.map((option) => ({ ...option }))}
          onChange={(e) => updateTime({ timeRange: e.target.value as TimeRangePreset })}
        />
        {time.selection.timeRange === 'custom' && (
          <DatePicker.RangePicker
            value={time.selection.customRange ? [...time.selection.customRange] : null}
            onChange={(range) => {
              const [start, end] = range ?? [];
              updateTime({ customRange: start && end ? ([start, end] as [Dayjs, Dayjs]) : null });
            }}
          />
        )}
        <Input
          aria-label="搜索镜像路径"
          placeholder="搜索镜像路径"
          allowClear
          maxLength={260}
          style={{ width: 240 }}
          value={search}
          onChange={(e) => setSearch(e.target.value)}
        />
      </Space>
      {content}
    </Space>
  );
}
