import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, within } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { MockApiClient } from '../../api/mockClient';

const mock = vi.hoisted(() => ({ getSafetyStatus: vi.fn() }));

vi.mock('../../api', () => ({
  apiClient: { getSafetyStatus: () => mock.getSafetyStatus() },
}));

const { SettingsPage } = await import('./SettingsPage');

describe('SettingsPage', () => {
  it('lists all seven safety sources with Chinese names', async () => {
    mock.getSafetyStatus.mockImplementation(() => new MockApiClient().getSafetyStatus());
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

    render(
      <QueryClientProvider client={queryClient}>
        <SettingsPage />
      </QueryClientProvider>,
    );

    const table = await screen.findByRole('table');
    const rows = within(table).getAllByRole('row').slice(1);
    expect(rows.map((row) => within(row).getAllByRole('cell')[0]?.textContent)).toEqual([
      '默认基线',
      '机器配置文件',
      '环境变量 BULWARK_SAFETY_CEILING',
      '主机类型（公司电脑）',
      '紧急开关标记',
      '紧急开关（本次运行）',
      '数据目录不受信任',
    ]);
    expect(within(rows[0]!).getByText('只记录模式')).toBeInTheDocument();
  });
});
