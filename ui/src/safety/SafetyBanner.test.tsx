import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '../api/errors';
import type { SafetyCeiling, SafetyStatus } from '../api/contracts.gen';

const mock = vi.hoisted(() => ({ getSafetyStatus: vi.fn() }));

vi.mock('../api', () => ({
  apiClient: { getSafetyStatus: () => mock.getSafetyStatus() },
}));

const { SafetyBanner } = await import('./SafetyBanner');

function status(ceiling: SafetyCeiling, offDetail = ''): SafetyStatus {
  return {
    ceiling,
    sources: [
      { name: 'Baseline', ceiling: 'ObserveOnly', detail: '默认基线' },
      { name: 'EnvironmentVariable', ceiling: ceiling === 'Off' ? 'Off' : null, detail: offDetail },
    ],
    panicInProgress: false,
    degradedMode: false,
  };
}

function renderBanner() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <SafetyBanner />
    </QueryClientProvider>,
  );
}

describe('SafetyBanner', () => {
  beforeEach(() => {
    mock.getSafetyStatus.mockReset();
  });

  it('shows a red "fully disabled" tag with the reason on hover when the ceiling is Off', async () => {
    mock.getSafetyStatus.mockResolvedValue(status('Off', 'BULWARK_SAFETY_CEILING=Off'));

    renderBanner();
    const tag = await screen.findByText('已完全禁用');
    fireEvent.mouseEnter(tag);

    expect(tag.closest('.ant-tag')).toHaveClass('ant-tag-red');
    expect(await screen.findByText('BULWARK_SAFETY_CEILING=Off')).toBeInTheDocument();
  });

  it('shows an orange "observe only" tag', async () => {
    mock.getSafetyStatus.mockResolvedValue(status('ObserveOnly'));

    renderBanner();

    expect((await screen.findByText('只记录模式')).closest('.ant-tag')).toHaveClass(
      'ant-tag-orange',
    );
  });

  it('shows a green "full protection" tag', async () => {
    mock.getSafetyStatus.mockResolvedValue(status('Full'));

    renderBanner();

    expect((await screen.findByText('完全保护')).closest('.ant-tag')).toHaveClass('ant-tag-green');
  });

  it('shows "unknown" when the status cannot be read', async () => {
    mock.getSafetyStatus.mockRejectedValue(new ApiError(-32010, '无法连接壁垒服务', null));

    renderBanner();

    expect(await screen.findByText('安全状态：未知')).toBeInTheDocument();
  });
});
