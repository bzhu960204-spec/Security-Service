import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { BootPerformanceRequest } from '../../api/contracts.gen';
import type { BootTrendChartProps } from './BootTrendChart';

const mock = vi.hoisted(() => ({ getBootPerformance: vi.fn() }));

vi.mock('../../api', () => ({
  apiClient: {
    getBootPerformance: (request: BootPerformanceRequest) => mock.getBootPerformance(request),
  },
}));

// jsdom 中无法渲染 ECharts：用按钮代替折线上的点，点击时同样回调 onSelect
vi.mock('./BootTrendChart', () => ({
  BootTrendChart: ({ boots, onSelect }: BootTrendChartProps) => (
    <div>
      {boots.map((boot, index) => (
        <button key={boot.bootStartedAt} type="button" onClick={() => onSelect(index)}>
          {`趋势点 ${index}`}
        </button>
      ))}
    </div>
  ),
}));

const { PerformancePage } = await import('./PerformancePage');
const { MockApiClient } = await import('../../api/mockClient');

function renderPage() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <PerformancePage />
    </QueryClientProvider>,
  );
}

// Descriptions（bordered）也渲染为 table：只取 Ant Design 表格
async function findDegradationRows(): Promise<HTMLElement[]> {
  const wrapper = await waitFor(() => {
    const element = document.querySelector<HTMLElement>('.ant-table-wrapper');
    if (!element) {
      throw new Error('degradation table not found');
    }
    return element;
  });
  return within(wrapper).getAllByRole('row').slice(1);
}

afterEach(() => {
  mock.getBootPerformance.mockReset();
});

const slow = { timeout: 30_000 };

describe('PerformancePage', () => {
  it('shows the reason when the boot performance log is unavailable', slow, async () => {
    mock.getBootPerformance.mockResolvedValue({
      available: false,
      unavailableReason: '需要管理员权限才能读取开机性能诊断日志。',
      boots: [],
    });

    renderPage();

    expect(
      await screen.findByText('无法读取开机性能日志：需要管理员权限才能读取开机性能诊断日志。'),
    ).toBeInTheDocument();
    expect(screen.getByText('性能体检')).toBeInTheDocument();
    expect(mock.getBootPerformance).toHaveBeenCalledWith({ count: 10 });
  });

  it(
    'shows the latest boot first and switches details when a trend point is clicked',
    slow,
    async () => {
      const client = new MockApiClient();
      mock.getBootPerformance.mockImplementation((request: BootPerformanceRequest) =>
        client.getBootPerformance(request),
      );

      renderPage();

      expect(await screen.findByText(/^最近一次开机/)).toBeInTheDocument();
      expect(screen.getByText('48.0 秒')).toBeInTheDocument();
      const rows = await findDegradationRows();
      expect(rows).toHaveLength(3);
      expect(within(rows[0]!).getByText('Microsoft OneDrive')).toBeInTheDocument();
      expect(within(rows[0]!).getByText('6.2 秒')).toBeInTheDocument();

      fireEvent.click(screen.getByRole('button', { name: '趋势点 1' }));

      expect(await screen.findByText('31.0 秒')).toBeInTheDocument();
      expect(screen.queryByText(/^最近一次开机/)).not.toBeInTheDocument();
      expect(screen.getByText('本次开机没有记录到拖慢项')).toBeInTheDocument();
    },
  );

  it('shows a hint when the latest boot has no degradations', slow, async () => {
    mock.getBootPerformance.mockResolvedValue({
      available: true,
      unavailableReason: null,
      boots: [
        {
          bootStartedAt: '2026-11-30T00:30:00Z',
          bootTimeMs: 30_000,
          mainPathBootTimeMs: 20_000,
          postBootTimeMs: 10_000,
          degradations: [],
        },
      ],
    });

    renderPage();

    expect(await screen.findByText('本次开机没有记录到拖慢项')).toBeInTheDocument();
  });
});
