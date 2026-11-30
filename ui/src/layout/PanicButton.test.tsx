import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { createMemoryRouter } from 'react-router';
import { RouterProvider } from 'react-router/dom';
import { message } from 'antd';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { SafetyStatus } from '../api/contracts.gen';

const mock = vi.hoisted(() => ({ runAdminCommand: vi.fn() }));

vi.mock('../api', () => ({
  apiClient: {
    getSafetyStatus: (): Promise<SafetyStatus> =>
      Promise.resolve({
        ceiling: 'Off',
        sources: [{ name: 'PanicFlag', ceiling: 'Off', detail: '紧急开关标记存在' }],
        panicInProgress: false,
        degradedMode: false,
      }),
    runAdminCommand: (request: unknown) => mock.runAdminCommand(request),
    onServerNotification: () => () => undefined,
    onNavigate: () => () => undefined,
  },
}));

const { AppLayout } = await import('./AppLayout');

function renderLayout() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createMemoryRouter([
    { path: '/', element: <AppLayout />, children: [{ index: true, element: <div /> }] },
  ]);
  return render(
    <QueryClientProvider client={queryClient}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  );
}

describe('PanicButton', () => {
  // 结果提示和查询刷新在调用返回之后才发生：测试结束前收尾，避免在 jsdom 拆除后还有 React 更新
  afterEach(() => {
    message.destroy();
  });

  it('stays enabled when the ceiling is Off and runs Panic after confirmation', async () => {
    mock.runAdminCommand.mockResolvedValue({ outcome: 'Succeeded', exitCode: 0 });
    renderLayout();

    expect(await screen.findByText('已完全禁用')).toBeInTheDocument();
    const button = screen.getByRole('button', { name: '紧急开关' });
    expect(button).toBeEnabled();

    fireEvent.click(button);
    expect(
      await screen.findByText('将完全禁用壁垒并撤销其做过的全部改动，需要管理员权限'),
    ).toBeInTheDocument();
    expect(mock.runAdminCommand).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole('button', { name: /确\s?定/ }));

    await waitFor(() =>
      expect(mock.runAdminCommand).toHaveBeenCalledWith({
        command: 'Panic',
        feature: null,
        mode: null,
        checkId: null,
        mutationId: null,
        changeId: null,
      }),
    );
    expect(await screen.findByText('操作已完成')).toBeInTheDocument();
  });
});
