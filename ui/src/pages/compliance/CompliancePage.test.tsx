import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  RpcErrorCodes,
  type ComplianceCheckInfo,
  type ComplianceReportInfo,
} from '../../api/contracts.gen';
import { ApiError } from '../../api/errors';
import { MockApiClient } from '../../api/mockClient';

const mock = vi.hoisted(() => ({
  getComplianceReport: vi.fn<() => Promise<ComplianceReportInfo | null>>(),
  runComplianceCheck: vi.fn<() => Promise<ComplianceReportInfo>>(),
}));

vi.mock('../../api', () => ({
  apiClient: {
    getComplianceReport: () => mock.getComplianceReport(),
    runComplianceCheck: () => mock.runComplianceCheck(),
  },
}));

const { CompliancePage } = await import('./CompliancePage');

function renderPage() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <CompliancePage />
    </QueryClientProvider>,
  );
}

function item(overrides: Partial<ComplianceCheckInfo> & { id: string }): ComplianceCheckInfo {
  return {
    title: overrides.id,
    category: 'Hardening',
    severity: 'Medium',
    status: 'Pass',
    detail: `${overrides.id} 的状态`,
    recommendation: null,
    remediationId: null,
    ...overrides,
  };
}

function report(
  overall: ComplianceReportInfo['overall'],
  checks: ComplianceCheckInfo[],
): ComplianceReportInfo {
  return { collectedAt: new Date(Date.now() - 5 * 60_000).toISOString(), overall, checks };
}

async function mockReport(): Promise<ComplianceReportInfo> {
  const data = await new MockApiClient().getComplianceReport();
  if (!data) {
    throw new Error('mock report missing');
  }
  return data;
}

function itemTitles(container: HTMLElement): (string | null)[] {
  return within(container)
    .queryAllByRole('listitem')
    .map((element) => element.getAttribute('aria-label'));
}

function panel(header: string): HTMLElement {
  const element = screen.getByText(header).closest<HTMLElement>('.ant-collapse-item');
  if (!element) {
    throw new Error(`panel ${header} not found`);
  }
  return element;
}

function listItem(title: string): HTMLElement {
  return screen.getByRole('listitem', { name: title });
}

const slow = { timeout: 30_000 };

beforeEach(async () => {
  mock.getComplianceReport.mockResolvedValue(await mockReport());
});

afterEach(() => {
  mock.getComplianceReport.mockReset();
  mock.runComplianceCheck.mockReset();
});

describe('CompliancePage', () => {
  it('shows a failing overall status, the check time and the status counts', slow, async () => {
    renderPage();

    expect(await screen.findByText('有 2 项不达标')).toBeInTheDocument();
    expect(screen.getByText('25 分钟前')).toBeInTheDocument();
    const stats = [...document.querySelectorAll('.ant-statistic')].map((s) => [
      s.querySelector('.ant-statistic-title')?.textContent,
      s.querySelector('.ant-statistic-content-value')?.textContent,
    ]);
    expect(stats).toEqual([
      ['达标', '14'],
      ['注意', '3'],
      ['不达标', '2'],
      ['不适用', '0'],
      ['未知', '1'],
    ]);
  });

  it(
    'describes a Warning overall status with the number of items needing attention',
    slow,
    async () => {
      mock.getComplianceReport.mockResolvedValue(
        report('Warning', [
          item({ id: 'a', status: 'Warning' }),
          item({ id: 'b', status: 'Fail', severity: 'Low' }),
          item({ id: 'c' }),
        ]),
      );
      renderPage();

      expect(await screen.findByText('有 2 项需要注意')).toBeInTheDocument();
    },
  );

  it('shows the overall status from the server without recomputing it', slow, async () => {
    mock.getComplianceReport.mockResolvedValue(
      report('Pass', [item({ id: 'a' }), item({ id: 'b', status: 'Unknown' })]),
    );
    renderPage();

    expect(await screen.findByText('全部达标')).toBeInTheDocument();
    expect(screen.getByText('5 分钟前')).toBeInTheDocument();
  });

  it('shows an empty state for a report that never ran and checks on demand', slow, async () => {
    mock.getComplianceReport.mockResolvedValue(null);
    mock.runComplianceCheck.mockResolvedValue(report('Pass', [item({ id: 'a' })]));
    renderPage();

    expect(await screen.findByText('尚未检查')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: '立即检查' }));

    expect(await screen.findByText('全部达标')).toBeInTheDocument();
    expect(mock.runComplianceCheck).toHaveBeenCalledTimes(1);
  });

  it(
    'groups checks by category in a fixed order, puts Fail and Warning first and expands groups that need attention',
    slow,
    async () => {
      renderPage();
      await screen.findByText('有 2 项不达标');

      // 标题后面跟着“n 项不达标”等标签，只取类别名
      const headers = [...document.querySelectorAll('.ant-collapse-title')].map(
        (title) => title.textContent?.split(/\d/)[0],
      );
      expect(headers).toEqual([
        '防病毒',
        '防火墙',
        '加密',
        '系统更新',
        '账户',
        '启动安全',
        '系统加固',
      ]);

      expect(itemTitles(panel('防病毒'))).toEqual([
        '实时保护',
        '最近的快速扫描',
        'Defender 防病毒处于活动状态',
        '病毒库新鲜度',
        '防篡改保护',
        '阻止潜在不需要的应用',
        '云保护',
      ]);
      expect(itemTitles(panel('系统加固'))[0]).toBe('远程桌面已关闭');
      expect(panel('防火墙')).toHaveClass('ant-collapse-item-active');
      expect(panel('加密')).toHaveClass('ant-collapse-item-active');
      expect(panel('账户')).not.toHaveClass('ant-collapse-item-active');
      expect(panel('启动安全')).not.toHaveClass('ant-collapse-item-active');
    },
  );

  it('filters to items that need attention with the switch', slow, async () => {
    renderPage();
    await screen.findByText('有 2 项不达标');

    fireEvent.click(screen.getByRole('switch', { name: '只看不达标' }));

    await waitFor(() =>
      expect(itemTitles(document.body)).toEqual([
        '实时保护',
        '最近的快速扫描',
        '防火墙（域 / 专用 / 公用）',
        '系统盘加密',
        '远程桌面已关闭',
      ]),
    );
    expect(screen.queryByText('账户')).not.toBeInTheDocument();
  });

  it('shows the severity and recommendation only for items that need attention', slow, async () => {
    mock.getComplianceReport.mockResolvedValue(
      report('Fail', [
        item({
          id: 'fail',
          title: '不达标项',
          status: 'Fail',
          severity: 'High',
          recommendation: '请开启',
        }),
        item({ id: 'pass', title: '达标项', severity: 'Low', recommendation: '不应显示的建议' }),
      ]),
    );
    renderPage();
    await screen.findByText('有 1 项不达标');

    const failing = listItem('不达标项');
    expect(within(failing).getByText('建议：请开启')).toBeInTheDocument();
    expect(within(failing).getByText('高')).toBeInTheDocument();
    expect(within(failing).getByLabelText('不达标')).toBeInTheDocument();
    const passing = listItem('达标项');
    expect(within(passing).queryByText(/不应显示的建议/)).not.toBeInTheDocument();
    expect(within(passing).queryByText('低')).not.toBeInTheDocument();
    expect(within(passing).getByLabelText('达标')).toBeInTheDocument();
  });

  it('re-checks through runComplianceCheck and shows a loading state meanwhile', slow, async () => {
    let resolve: (value: ComplianceReportInfo) => void = () => undefined;
    mock.runComplianceCheck.mockReturnValue(
      new Promise<ComplianceReportInfo>((r) => {
        resolve = r;
      }),
    );
    renderPage();
    await screen.findByText('有 2 项不达标');

    fireEvent.click(screen.getByRole('button', { name: /重新检查/ }));

    await waitFor(() =>
      expect(screen.getByRole('button', { name: /重新检查/ })).toHaveClass('ant-btn-loading'),
    );
    expect(mock.runComplianceCheck).toHaveBeenCalledTimes(1);
    resolve(report('Pass', [item({ id: 'a' })]));
    expect(await screen.findByText('全部达标')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /重新检查/ })).not.toHaveClass('ant-btn-loading');
  });

  it('shows the server message when the re-check is rate limited', slow, async () => {
    mock.runComplianceCheck.mockRejectedValue(
      new ApiError(RpcErrorCodes.RateLimited, '请求过于频繁，请稍后再试。', null),
    );
    renderPage();
    await screen.findByText('有 2 项不达标');

    fireEvent.click(screen.getByRole('button', { name: /重新检查/ }));

    expect(await screen.findByText('请求过于频繁，请稍后再试。')).toBeInTheDocument();
    expect(screen.getByText('有 2 项不达标')).toBeInTheDocument();
  });
});
