import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, renderHook, screen } from '@testing-library/react';
import { message } from 'antd';
import type { ReactNode } from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { AdminCommandOutcome } from '../api/contracts.gen';
import { ApiError } from '../api/errors';

const mock = vi.hoisted(() => ({ runAdminCommand: vi.fn() }));

vi.mock('../api', () => ({
  apiClient: { runAdminCommand: (request: unknown) => mock.runAdminCommand(request) },
}));

const { useAdminCommand } = await import('./useAdminCommand');

function setup() {
  const queryClient = new QueryClient();
  const invalidate = vi.spyOn(queryClient, 'invalidateQueries').mockResolvedValue();
  const wrapper = ({ children }: { children: ReactNode }) => (
    <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
  );
  const hook = renderHook(() => useAdminCommand(), { wrapper });
  return { hook, invalidate };
}

afterEach(() => {
  message.destroy();
  mock.runAdminCommand.mockReset();
});

describe('useAdminCommand', () => {
  it.each<[AdminCommandOutcome, string]>([
    ['Cancelled', '已取消'],
    ['Denied', '需要管理员权限'],
    ['ServiceUnavailable', '无法连接壁垒服务'],
    ['PartiallySucceeded', '部分完成，请查看详情'],
    ['Failed', '操作失败，详细信息见日志'],
  ])('shows a Chinese hint when the outcome is %s', async (outcome, text) => {
    mock.runAdminCommand.mockResolvedValue({ outcome, exitCode: -1 });
    const { hook } = setup();

    await act(async () => {
      await hook.result.current.run({ command: 'Panic' });
    });

    expect(await screen.findByText(text)).toBeInTheDocument();
  });

  it('fills unused fields with null and refreshes queries after success', async () => {
    mock.runAdminCommand.mockResolvedValue({ outcome: 'Succeeded', exitCode: 0 });
    const { hook, invalidate } = setup();

    let result;
    await act(async () => {
      result = await hook.result.current.run({ command: 'RevertMutation', mutationId: 5 });
    });

    expect(result).toEqual({ outcome: 'Succeeded', exitCode: 0 });
    expect(mock.runAdminCommand).toHaveBeenCalledWith({
      command: 'RevertMutation',
      feature: null,
      mode: null,
      checkId: null,
      mutationId: 5,
      changeId: null,
    });
    expect(invalidate.mock.calls.map(([filters]) => filters?.queryKey)).toEqual([
      ['safetyStatus'],
      ['features'],
      ['mutations'],
    ]);
    expect(await screen.findByText('操作已完成')).toBeInTheDocument();
  });

  it('shows the bridge error message when the request is rejected', async () => {
    mock.runAdminCommand.mockRejectedValue(new ApiError(-32005, '另一个管理员操作正在进行', null));
    const { hook } = setup();

    await act(async () => {
      await hook.result.current.run({ command: 'Panic' });
    });

    expect(await screen.findByText('另一个管理员操作正在进行')).toBeInTheDocument();
    expect(hook.result.current.running).toBe(false);
  });

  it('reports running while the command is in progress', async () => {
    let finish: (value: unknown) => void = () => undefined;
    mock.runAdminCommand.mockReturnValue(new Promise((resolve) => (finish = resolve)));
    const { hook } = setup();

    let pending: Promise<unknown> = Promise.resolve();
    act(() => {
      pending = hook.result.current.run({ command: 'Panic' });
    });
    expect(hook.result.current.running).toBe(true);

    await act(async () => {
      finish({ outcome: 'Succeeded', exitCode: 0 });
      await pending;
    });
    expect(hook.result.current.running).toBe(false);
  });
});
