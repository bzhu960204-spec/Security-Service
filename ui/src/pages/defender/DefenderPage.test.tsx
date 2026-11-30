import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type {
  DefenderStatusInfo,
  DefenderThreatInfo,
  MutationResult,
  SafetyCeiling,
  SafetyStatus,
  StartDefenderScanRequest,
} from '../../api/contracts.gen';

const mock = vi.hoisted(() => ({
  getDefenderStatus: vi.fn<() => Promise<DefenderStatusInfo>>(),
  getDefenderThreats: vi.fn<() => Promise<DefenderThreatInfo[]>>(),
  startDefenderScan: vi.fn<(request: StartDefenderScanRequest) => Promise<MutationResult>>(),
  updateDefenderSignatures: vi.fn<() => Promise<MutationResult>>(),
  getSafetyStatus: vi.fn<() => Promise<SafetyStatus>>(),
}));

vi.mock('../../api', () => ({
  apiClient: {
    getDefenderStatus: () => mock.getDefenderStatus(),
    getDefenderThreats: () => mock.getDefenderThreats(),
    startDefenderScan: (request: StartDefenderScanRequest) => mock.startDefenderScan(request),
    updateDefenderSignatures: () => mock.updateDefenderSignatures(),
    getSafetyStatus: () => mock.getSafetyStatus(),
  },
}));

const { DefenderPage } = await import('./DefenderPage');

const dayMs = 86_400_000;

function renderPage() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <DefenderPage />
    </QueryClientProvider>,
  );
}

function status(overrides: Partial<DefenderStatusInfo> = {}): DefenderStatusInfo {
  return {
    available: true,
    unavailableReason: null,
    amRunningMode: 'Normal',
    antivirusEnabled: true,
    realTimeProtectionEnabled: true,
    behaviorMonitorEnabled: true,
    isTamperProtected: null,
    engineVersion: '1.1.1.1',
    signatureVersion: '1.2.3.4',
    signatureLastUpdated: new Date(Date.now() - dayMs).toISOString(),
    quickScanEndTime: null,
    fullScanEndTime: null,
    currentScan: null,
    currentUpdate: null,
    ...overrides,
  };
}

function safety(ceiling: SafetyCeiling): SafetyStatus {
  return { ceiling, sources: [], panicInProgress: false, degradedMode: false };
}

function button(name: RegExp): HTMLElement {
  return screen.getByRole('button', { name });
}

const scanButtons = [/快速扫描/, /全盘扫描/, /自定义扫描/];
const slow = { timeout: 30_000 };

beforeEach(() => {
  mock.getDefenderStatus.mockResolvedValue(status());
  mock.getDefenderThreats.mockResolvedValue([]);
  mock.getSafetyStatus.mockResolvedValue(safety('ObserveOnly'));
});

afterEach(() => {
  vi.clearAllMocks();
});

describe('DefenderPage', () => {
  it('shows a green protecting state in Normal mode', slow, async () => {
    renderPage();

    const tag = await screen.findByTestId('protection-state');
    expect(tag).toHaveTextContent('正在保护');
    expect(tag).toHaveClass('ant-tag-green');
    // 防篡改保护为 null
    expect(screen.getByText('未知')).toBeInTheDocument();
  });

  it('shows an orange hint in passive mode', slow, async () => {
    mock.getDefenderStatus.mockResolvedValue(status({ amRunningMode: 'Passive Mode' }));
    renderPage();

    const tag = await screen.findByTestId('protection-state');
    expect(tag).toHaveTextContent('另一款杀毒软件正在作为主防护运行');
    expect(tag).toHaveClass('ant-tag-orange');
  });

  it('shows the reason when Defender is unavailable', slow, async () => {
    mock.getDefenderStatus.mockResolvedValue(
      status({ available: false, unavailableReason: '无法连接 Defender 的 WMI 接口' }),
    );
    renderPage();

    const tag = await screen.findByTestId('protection-state');
    expect(tag).toHaveTextContent('不可用');
    expect(tag).not.toHaveClass('ant-tag-green');
    expect(screen.getByText('无法连接 Defender 的 WMI 接口')).toBeInTheDocument();
  });

  it('colors a signature older than 7 days red', slow, async () => {
    mock.getDefenderStatus.mockResolvedValue(
      status({ signatureLastUpdated: new Date(Date.now() - 8 * dayMs).toISOString() }),
    );
    renderPage();

    expect(await screen.findByTestId('signature-age')).toHaveClass('ant-typography-danger');
  });

  it('disables the scan buttons while a scan is running', slow, async () => {
    mock.getDefenderStatus.mockResolvedValue(
      status({
        currentScan: {
          operation: 'QuickScan',
          startedAt: new Date(Date.now() - 65_000).toISOString(),
        },
      }),
    );
    renderPage();

    expect((await screen.findAllByText(/正在进行快速扫描，已用时 01:0\d/)).length).toBeGreaterThan(
      0,
    );
    for (const name of scanButtons) {
      expect(button(name)).toBeDisabled();
    }
    expect(button(/更新病毒库/)).toBeEnabled();
  });

  it('disables every action when the safety ceiling is Off', slow, async () => {
    mock.getSafetyStatus.mockResolvedValue(safety('Off'));
    renderPage();

    await waitFor(() => expect(button(/更新病毒库/)).toBeDisabled());
    for (const name of scanButtons) {
      expect(button(name)).toBeDisabled();
    }
  });

  it('starts a quick scan and reports that it has started', slow, async () => {
    mock.startDefenderScan.mockResolvedValue({
      disposition: 'Applied',
      mutationId: 1,
      message: '已开始扫描',
    });
    renderPage();
    await screen.findByTestId('protection-state');

    fireEvent.click(button(/快速扫描/));

    await waitFor(() => expect(mock.startDefenderScan).toHaveBeenCalledWith({ kind: 'Quick' }));
    expect(await screen.findByText('已开始')).toBeInTheDocument();
  });

  it('explains a Skipped result', slow, async () => {
    mock.updateDefenderSignatures.mockResolvedValue({
      disposition: 'Skipped',
      mutationId: null,
      message: '壁垒已完全禁用，未执行',
    });
    renderPage();
    await screen.findByTestId('protection-state');

    fireEvent.click(button(/更新病毒库/));

    expect(await screen.findByText('壁垒已完全禁用，未执行')).toBeInTheDocument();
  });

  it('shows an empty threat list', slow, async () => {
    renderPage();

    expect(await screen.findByText('没有威胁记录')).toBeInTheDocument();
  });

  it('lists threats with translated severity and activity', slow, async () => {
    mock.getDefenderThreats.mockResolvedValue([
      {
        threatId: 1,
        threatName: 'Virus:DOS/EICAR_Test_File',
        severityId: 5,
        detectedAt: new Date(Date.now() - dayMs).toISOString(),
        actionTaken: '已隔离',
        isActive: false,
      },
    ]);
    renderPage();

    expect(await screen.findByText('Virus:DOS/EICAR_Test_File')).toBeInTheDocument();
    expect(screen.getByText('严重')).toBeInTheDocument();
    expect(screen.getByText('已隔离')).toBeInTheDocument();
  });
});
