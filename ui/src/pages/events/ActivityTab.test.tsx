import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type {
  ActivityQuery,
  NetworkActivityInfo,
  NetworkActivityPage,
  ProcessActivityInfo,
  ProcessActivityPage,
  SysmonStatusInfo,
} from '../../api/contracts.gen';
import { searchDebounceMs } from './activityText';

const mock = vi.hoisted(() => ({
  getSysmonStatus: vi.fn<() => Promise<SysmonStatusInfo>>(),
  queryProcessActivity: vi.fn<(query: ActivityQuery) => Promise<ProcessActivityPage>>(),
  queryNetworkActivity: vi.fn<(query: ActivityQuery) => Promise<NetworkActivityPage>>(),
}));

vi.mock('../../api', () => ({
  apiClient: {
    getSysmonStatus: () => mock.getSysmonStatus(),
    queryProcessActivity: (query: ActivityQuery) => mock.queryProcessActivity(query),
    queryNetworkActivity: (query: ActivityQuery) => mock.queryNetworkActivity(query),
  },
}));

const { ActivityTab } = await import('./ActivityTab');

const configPath = 'C:\\Program Files\\Bulwark\\sysmon\\bulwark-sysmon.xml';
const installCommand = `Sysmon64.exe -accepteula -i "${configPath}"`;
const updateConfigCommand = `Sysmon64.exe -c "${configPath}"`;

function status(patch: Partial<SysmonStatusInfo>): SysmonStatusInfo {
  return {
    state: 'Running',
    version: '15.15',
    config: 'Recommended',
    recommendedConfigPath: configPath,
    installCommand,
    updateConfigCommand,
    ...patch,
  };
}

function processItem(id: number, patch: Partial<ProcessActivityInfo> = {}): ProcessActivityInfo {
  return {
    id,
    occurredAt: '2026-11-30T08:00:00Z',
    processId: 1000 + id,
    image: `C:\\Apps\\app${id}.exe`,
    commandLine: `app${id}.exe --flag`,
    commandLineRedacted: false,
    userName: 'PC\\bob',
    integrityLevel: 'Medium',
    company: 'Example Corp',
    description: `应用 ${id}`,
    parentImage: 'C:\\Windows\\explorer.exe',
    ...patch,
  };
}

function networkItem(id: number, patch: Partial<NetworkActivityInfo> = {}): NetworkActivityInfo {
  return {
    id,
    occurredAt: '2026-11-30T08:00:00Z',
    processId: 2000 + id,
    image: `C:\\Apps\\net${id}.exe`,
    userName: 'PC\\bob',
    protocol: 'tcp',
    initiated: true,
    destinationIp: '203.0.113.5',
    destinationHostname: null,
    destinationPort: 443,
    ...patch,
  };
}

function renderTab() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <ActivityTab />
    </QueryClientProvider>,
  );
}

/** 包含某个文本（例如进程文件名）的表格行 */
async function findRow(text: string): Promise<HTMLElement> {
  const cell = await screen.findByText(text);
  const row = cell.closest('tr');
  if (!row) {
    throw new Error(`no table row contains ${text}`);
  }
  return row;
}

function processRequests(): ActivityQuery[] {
  return mock.queryProcessActivity.mock.calls.map(([query]) => query);
}

// 渲染 Ant Design 表格在 jsdom 中较慢
const slow = { timeout: 30_000 };

beforeEach(() => {
  mock.getSysmonStatus.mockResolvedValue(status({}));
  mock.queryProcessActivity.mockResolvedValue({ items: [processItem(1)], nextBeforeId: null });
  mock.queryNetworkActivity.mockResolvedValue({ items: [networkItem(1)], nextBeforeId: null });
});

afterEach(() => {
  vi.clearAllMocks();
});

describe('ActivityTab', () => {
  it(
    'shows the install hint and the copyable install command when Sysmon is not installed',
    slow,
    async () => {
      mock.getSysmonStatus.mockResolvedValue(
        status({ state: 'NotInstalled', version: null, config: 'Unknown' }),
      );
      renderTab();

      expect(await screen.findByText(/行为日志需要微软 Sysmon/)).toBeInTheDocument();
      expect(screen.getByText(installCommand)).toBeInTheDocument();
      expect(document.querySelector('.ant-typography-copy')).not.toBeNull();
      expect(screen.queryByText(updateConfigCommand)).not.toBeInTheDocument();
    },
  );

  it('warns that an untrusted Sysmon is not read', slow, async () => {
    mock.getSysmonStatus.mockResolvedValue(status({ state: 'Untrusted', config: 'Unknown' }));
    renderTab();

    expect(
      await screen.findByText('检测到的 Sysmon 不是微软签名的版本，已停止读取'),
    ).toBeInTheDocument();
    expect(screen.queryByText(installCommand)).not.toBeInTheDocument();
  });

  it('shows a warning when Sysmon is stopped', slow, async () => {
    mock.getSysmonStatus.mockResolvedValue(status({ state: 'Stopped' }));
    renderTab();

    expect(await screen.findByText('Sysmon 服务已停止，行为日志暂停记录')).toBeInTheDocument();
  });

  it('shows the copyable update command when Sysmon runs another configuration', slow, async () => {
    mock.getSysmonStatus.mockResolvedValue(status({ config: 'Other' }));
    renderTab();

    expect(await screen.findByText(/使用的不是壁垒推荐的配置/)).toBeInTheDocument();
    expect(screen.getByText(updateConfigCommand)).toBeInTheDocument();
  });

  it('shows running with the recommended configuration without any command', slow, async () => {
    renderTab();

    expect(
      await screen.findByText('Sysmon 运行中（版本 15.15），使用壁垒推荐配置'),
    ).toBeInTheDocument();
    expect(screen.queryByText(installCommand)).not.toBeInTheDocument();
    expect(screen.queryByText(updateConfigCommand)).not.toBeInTheDocument();
  });

  it('shows redacted command lines as visible to administrators only', slow, async () => {
    mock.queryProcessActivity.mockResolvedValue({
      items: [
        processItem(2, { commandLine: null, commandLineRedacted: true, userName: 'PC\\alice' }),
        processItem(1),
      ],
      nextBeforeId: null,
    });
    renderTab();

    expect(within(await findRow('app2.exe')).getByText('仅管理员可见')).toBeInTheDocument();
    const own = await findRow('app1.exe');
    expect(within(own).getByText('app1.exe --flag')).toBeInTheDocument();
    expect(within(own).getByText('Example Corp / 应用 1')).toBeInTheDocument();
    expect(within(own).queryByText('仅管理员可见')).not.toBeInTheDocument();
  });

  it('debounces the image search by 500 ms', slow, async () => {
    renderTab();
    await screen.findByText('app1.exe --flag');
    expect(processRequests().at(-1)).toMatchObject({
      imageContains: null,
      beforeId: null,
      limit: 50,
    });

    fireEvent.change(screen.getByRole('textbox', { name: '搜索镜像路径' }), {
      target: { value: 'note' },
    });
    await new Promise((resolve) => setTimeout(resolve, searchDebounceMs / 2));
    expect(processRequests().some((query) => query.imageContains === 'note')).toBe(false);

    await waitFor(() => expect(processRequests().at(-1)).toMatchObject({ imageContains: 'note' }));
  });

  it('switches to the network view and shows direction and destination', slow, async () => {
    mock.queryNetworkActivity.mockResolvedValue({
      items: [
        networkItem(2, { initiated: false, protocol: 'udp', destinationHostname: 'printer.local' }),
        networkItem(1),
      ],
      nextBeforeId: null,
    });
    renderTab();
    await screen.findByText('app1.exe --flag');
    expect(mock.queryNetworkActivity).not.toHaveBeenCalled();

    fireEvent.click(screen.getByText('网络连接'));

    const inbound = await findRow('net2.exe');
    expect(within(inbound).getByText('入站')).toBeInTheDocument();
    expect(within(inbound).getByText('UDP')).toBeInTheDocument();
    expect(within(inbound).getByText('printer.local')).toBeInTheDocument();
    const outbound = await findRow('net1.exe');
    expect(within(outbound).getByText('本机发起')).toBeInTheDocument();
    expect(within(outbound).getByText('203.0.113.5')).toBeInTheDocument();
    expect(mock.queryNetworkActivity.mock.calls[0]?.[0]).toMatchObject({
      beforeId: null,
      limit: 50,
    });
  });

  it('shows the empty state when there are no records', slow, async () => {
    mock.queryProcessActivity.mockResolvedValue({ items: [], nextBeforeId: null });
    renderTab();

    expect(await screen.findByText('暂无进程启动记录')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: '加载更多' })).not.toBeInTheDocument();
  });
});
