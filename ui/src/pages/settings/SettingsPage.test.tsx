import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { MutationQueryRequest } from '../../api/contracts.gen';
import type { DesktopPreferences } from '../../api/shell';

const mock = vi.hoisted(() => ({ runAdminCommand: vi.fn(), setPreferences: vi.fn() }));

vi.mock('../../api', async () => {
  const { MockApiClient } = await import('../../api/mockClient');
  const client = new MockApiClient();
  return {
    apiClient: {
      getSafetyStatus: () => client.getSafetyStatus(),
      getFeatures: () => client.getFeatures(),
      queryMutations: (request: MutationQueryRequest) => client.queryMutations(request),
      getPreferences: () => client.getPreferences(),
      setPreferences: (preferences: DesktopPreferences) => mock.setPreferences(preferences),
      runAdminCommand: (request: unknown) => mock.runAdminCommand(request),
    },
  };
});

const { SettingsPage } = await import('./SettingsPage');

function renderPage() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <SettingsPage />
    </QueryClientProvider>,
  );
}

async function findCard(title: string): Promise<HTMLElement> {
  const heading = await screen.findByText(title, { selector: '.ant-card-head-title' });
  const card = heading.closest<HTMLElement>('.ant-card');
  if (!card) {
    throw new Error(`card ${title} not found`);
  }
  return card;
}

async function findRows(card: HTMLElement): Promise<HTMLElement[]> {
  const table = await within(card).findByRole('table');
  return within(table).getAllByRole('row').slice(1);
}

function rowContaining(rows: HTMLElement[], text: string): HTMLElement {
  const row = rows.find((r) => within(r).queryByText(text) !== null);
  if (!row) {
    throw new Error(`row ${text} not found`);
  }
  return row;
}

afterEach(() => {
  mock.runAdminCommand.mockReset();
  mock.setPreferences.mockReset();
});

// 渲染多张 Ant Design 表格在 jsdom 中较慢
const slow = { timeout: 30_000 };

describe('SettingsPage', () => {
  it('turns off system notifications through shell.setPreferences', slow, async () => {
    mock.setPreferences.mockResolvedValue({ notificationsEnabled: false });
    renderPage();

    const toggle = await screen.findByRole('switch', { name: '安全事件系统通知' });
    expect(toggle).toBeChecked();
    fireEvent.click(toggle);

    await waitFor(() => expect(mock.setPreferences).toHaveBeenCalledTimes(1));
    expect(mock.setPreferences.mock.calls[0]?.[0]).toEqual({ notificationsEnabled: false });
    await waitFor(() => expect(toggle).not.toBeChecked());
  });
  it('lists all seven safety sources with Chinese names', slow, async () => {
    renderPage();

    const rows = await findRows(await findCard('安全上限'));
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

  it(
    'lists features with modes and state, and only allows restarting a faulted feature',
    slow,
    async () => {
      renderPage();

      const rows = await findRows(await findCard('功能'));
      expect(rows).toHaveLength(6);
      const faulted = rowContaining(rows, '自启动守护');
      expect(within(faulted).getByText('故障')).toBeInTheDocument();
      expect(within(faulted).getByText('拦截')).toBeInTheDocument();
      expect(within(faulted).getByText('运行失败，将自动重试（模拟数据）')).toBeInTheDocument();
      expect(within(faulted).getByRole('button', { name: '重新启动' })).toBeEnabled();
      expect(
        within(rowContaining(rows, '合规检查')).getByRole('button', { name: '重新启动' }),
      ).toBeDisabled();
    },
  );

  it(
    'explains on hover why the effective mode differs from the configured mode',
    slow,
    async () => {
      renderPage();

      const rows = await findRows(await findCard('功能'));
      const effective = within(rowContaining(rows, '自启动守护')).getByText('只记录');
      fireEvent.mouseEnter(effective);

      expect(await screen.findByText('受安全上限限制')).toBeInTheDocument();
    },
  );

  it('restarts a faulted feature through the RestartFeature admin command', slow, async () => {
    mock.runAdminCommand.mockResolvedValue({ outcome: 'Succeeded', exitCode: 0 });
    renderPage();

    const rows = await findRows(await findCard('功能'));
    fireEvent.click(
      within(rowContaining(rows, '自启动守护')).getByRole('button', { name: '重新启动' }),
    );

    await waitFor(() =>
      expect(mock.runAdminCommand).toHaveBeenCalledWith({
        command: 'RestartFeature',
        feature: 'autostart.guard',
        mode: null,
        checkId: null,
        mutationId: null,
        changeId: null,
      }),
    );
  });

  it('changes the mode through the SetFeatureMode admin command', slow, async () => {
    mock.runAdminCommand.mockResolvedValue({ outcome: 'Succeeded', exitCode: 0 });
    renderPage();

    await findRows(await findCard('功能'));
    fireEvent.mouseDown(screen.getByRole('combobox', { name: '修改 合规检查 的模式' }));
    fireEvent.click(await screen.findByTitle('拦截'));

    await waitFor(() =>
      expect(mock.runAdminCommand).toHaveBeenCalledWith(
        expect.objectContaining({
          command: 'SetFeatureMode',
          feature: 'compliance.check',
          mode: 'Enforce',
        }),
      ),
    );
  });

  it('pages mutation records and reverts a revertible one after confirmation', slow, async () => {
    mock.runAdminCommand.mockResolvedValue({ outcome: 'Succeeded', exitCode: 0 });
    renderPage();

    const card = await findCard('改动记录');
    expect(await findRows(card)).toHaveLength(50);
    fireEvent.click(within(card).getByRole('button', { name: '加载更多' }));
    await waitFor(async () => expect(await findRows(card)).toHaveLength(60));
    expect(within(card).queryByRole('button', { name: '加载更多' })).not.toBeInTheDocument();

    const rows = await findRows(card);
    const revertible = rowContaining(rows, '回滚自启动项变化（模拟 57）');
    fireEvent.click(within(revertible).getByRole('button', { name: /撤\s?销/ }));
    fireEvent.click(await screen.findByRole('button', { name: /确\s?定/ }));

    await waitFor(() =>
      expect(mock.runAdminCommand).toHaveBeenCalledWith(
        expect.objectContaining({ command: 'RevertMutation', mutationId: 57 }),
      ),
    );
  });
});
