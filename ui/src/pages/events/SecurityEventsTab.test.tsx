import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type {
  EventPage,
  EventQueryRequest,
  SecurityEventInfo,
  ServerNotification,
} from '../../api/contracts.gen';

const mock = vi.hoisted(() => ({
  queryEvents: vi.fn<(request: EventQueryRequest) => Promise<EventPage>>(),
  listeners: new Set<(notification: ServerNotification) => void>(),
}));

vi.mock('../../api', () => ({
  apiClient: {
    queryEvents: (request: EventQueryRequest) => mock.queryEvents(request),
    onServerNotification: (listener: (notification: ServerNotification) => void) => {
      mock.listeners.add(listener);
      return () => {
        mock.listeners.delete(listener);
      };
    },
  },
}));

const { useServerNotifications } = await import('../../api/notifications');
const { SecurityEventsTab } = await import('./SecurityEventsTab');

function event(id: number, patch: Partial<SecurityEventInfo> = {}): SecurityEventInfo {
  return {
    id,
    occurredAt: '2026-11-30T08:00:00Z',
    category: 'system',
    kind: 'safety.ceiling',
    severity: 'Warning',
    feature: null,
    outcome: 'Observed',
    subject: null,
    summary: `事件 ${id}`,
    correlationId: null,
    ...patch,
  };
}

/** 与服务端一致：按 id 倒序，beforeId 之前的 limit 条 */
function pageOf(total: number, request: EventQueryRequest): EventPage {
  const start = request.beforeId === null ? total : request.beforeId - 1;
  const items: SecurityEventInfo[] = [];
  for (let id = start; id >= 1 && items.length < request.limit; id--) {
    items.push(event(id));
  }
  const last = items.at(-1);
  return { items, nextBeforeId: last && last.id > 1 ? last.id : null };
}

function Harness() {
  useServerNotifications();
  return <SecurityEventsTab />;
}

function renderTab() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <Harness />
    </QueryClientProvider>,
  );
}

function emit(notification: ServerNotification) {
  act(() => {
    for (const listener of mock.listeners) {
      listener(notification);
    }
  });
}

function requests(): EventQueryRequest[] {
  return mock.queryEvents.mock.calls.map(([request]) => request);
}

async function findRows(): Promise<HTMLElement[]> {
  const table = await screen.findByRole('table');
  return within(table).getAllByRole('row').slice(1);
}

// 渲染 Ant Design 表格在 jsdom 中较慢
const slow = { timeout: 30_000 };

beforeEach(() => {
  mock.queryEvents.mockImplementation((request) => Promise.resolve(pageOf(120, request)));
});

afterEach(() => {
  mock.queryEvents.mockReset();
  mock.listeners.clear();
});

describe('SecurityEventsTab', () => {
  it('queries the last 7 days by default with the first-page request', slow, async () => {
    renderTab();

    await screen.findByText('事件 120');
    const [first] = requests();
    expect(first).toMatchObject({
      to: null,
      category: null,
      minSeverity: null,
      beforeId: null,
      limit: 50,
    });
    expect(typeof first?.from).toBe('string');
  });

  it('requeries with the selected minimum severity and category', slow, async () => {
    renderTab();
    await screen.findByText('事件 120');

    fireEvent.mouseDown(screen.getByRole('combobox', { name: '最低严重级别' }));
    fireEvent.click(await screen.findByTitle('严重'));
    await waitFor(() =>
      expect(requests().at(-1)).toMatchObject({ minSeverity: 'Critical', beforeId: null }),
    );

    fireEvent.mouseDown(screen.getByRole('combobox', { name: '类别' }));
    fireEvent.click(await screen.findByTitle('启动项'));
    await waitFor(() =>
      expect(requests().at(-1)).toMatchObject({
        minSeverity: 'Critical',
        category: 'autostart',
      }),
    );
  });

  it('shows category, severity and outcome in Chinese', slow, async () => {
    mock.queryEvents.mockResolvedValue({
      items: [
        event(2, { category: 'autostart', severity: 'Critical', outcome: 'Simulated' }),
        event(1, { category: 'defender', severity: 'Info', outcome: 'Blocked' }),
      ],
      nextBeforeId: null,
    });
    renderTab();
    await screen.findByText('事件 2');

    const rows = await findRows();
    expect(within(rows[0]!).getByText('启动项')).toBeInTheDocument();
    expect(within(rows[0]!).getByText('严重')).toBeInTheDocument();
    expect(within(rows[0]!).getByText('只记录')).toBeInTheDocument();
    expect(within(rows[1]!).getByText('病毒查杀')).toBeInTheDocument();
    expect(within(rows[1]!).getByText('信息')).toBeInTheDocument();
    expect(within(rows[1]!).getByText('已拦截')).toBeInTheDocument();
  });

  it('hides the correlation ID column until it is turned on', slow, async () => {
    mock.queryEvents.mockResolvedValue({
      items: [event(1, { correlationId: 'abc123' })],
      nextBeforeId: null,
    });
    renderTab();
    await screen.findByText('事件 1');

    expect(screen.queryByText('abc123')).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('checkbox', { name: '显示关联 ID' }));

    expect(await screen.findByText('abc123')).toBeInTheDocument();
  });

  it('loads the next page with NextBeforeId when scrolled near the bottom', slow, async () => {
    renderTab();
    await screen.findByText('事件 120');
    expect(await findRows()).toHaveLength(50);

    const container = screen.getByTestId('events-scroll');
    Object.defineProperty(container, 'scrollHeight', { configurable: true, value: 2000 });
    Object.defineProperty(container, 'clientHeight', { configurable: true, value: 500 });
    container.scrollTop = 1400;
    fireEvent.scroll(container);

    await waitFor(() => expect(requests().at(-1)).toMatchObject({ beforeId: 71, limit: 50 }));
    await waitFor(async () => expect(await findRows()).toHaveLength(100));
  });

  it('does not load more while far from the bottom', slow, async () => {
    renderTab();
    await screen.findByText('事件 120');

    const container = screen.getByTestId('events-scroll');
    Object.defineProperty(container, 'scrollHeight', { configurable: true, value: 2000 });
    Object.defineProperty(container, 'clientHeight', { configurable: true, value: 500 });
    container.scrollTop = 100;
    fireEvent.scroll(container);

    expect(requests()).toHaveLength(1);
  });

  it('refreshes the first page and shows a hint after EventsAppended', slow, async () => {
    renderTab();
    await screen.findByText('事件 120');
    mock.queryEvents.mockImplementation((request) => Promise.resolve(pageOf(121, request)));

    emit({ topic: 'EventsAppended', maxSeverity: 'Warning' });

    expect(await screen.findByText('有新事件')).toBeInTheDocument();
    expect(await screen.findByText('事件 121')).toBeInTheDocument();
    expect(requests().at(-1)).toMatchObject({ beforeId: null });
  });

  it('shows the empty state when there are no events', slow, async () => {
    mock.queryEvents.mockResolvedValue({ items: [], nextBeforeId: null });
    renderTab();

    expect(await screen.findByText('暂无事件')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: '加载更多' })).not.toBeInTheDocument();
  });
});
