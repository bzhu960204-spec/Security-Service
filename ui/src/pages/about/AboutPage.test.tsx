import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, render, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '../../api/errors';
import type { ConnectionState } from '../../api/shell';

const mock = vi.hoisted(() => ({
  getShellInfo: vi.fn(),
  getServerInfo: vi.fn(),
  listeners: new Set<(state: ConnectionState) => void>(),
}));

vi.mock('../../api', () => ({
  apiClient: {
    getShellInfo: () => mock.getShellInfo(),
    getServerInfo: () => mock.getServerInfo(),
    onConnectionChanged: (listener: (state: ConnectionState) => void) => {
      mock.listeners.add(listener);
      return () => {
        mock.listeners.delete(listener);
      };
    },
  },
}));

const { AboutPage } = await import('./AboutPage');

function renderPage() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <AboutPage />
    </QueryClientProvider>,
  );
}

function emit(state: ConnectionState) {
  act(() => {
    for (const listener of mock.listeners) {
      listener(state);
    }
  });
}

describe('AboutPage', () => {
  beforeEach(() => {
    mock.listeners.clear();
    mock.getShellInfo.mockReset();
    mock.getServerInfo.mockReset();
    mock.getShellInfo.mockResolvedValue({
      desktopVersion: '1',
      environment: 'Test',
      connected: true,
    });
  });

  it('shows the error message and correlation id when the request fails', async () => {
    mock.getServerInfo.mockRejectedValue(new ApiError(-32010, '无法连接壁垒服务', 'corr-123'));

    renderPage();

    expect(await screen.findByText('无法连接壁垒服务')).toBeInTheDocument();
    expect(screen.getByText(/corr-123/)).toBeInTheDocument();
  });

  it('shows the server version and environment when connected', async () => {
    mock.getServerInfo.mockResolvedValue({
      productVersion: '0.1.0',
      apiVersion: 1,
      environment: 'Development',
      startedAtUtc: '2026-11-04T00:00:00Z',
      uptimeSeconds: 65,
    });

    renderPage();

    expect(await screen.findByText('0.1.0')).toBeInTheDocument();
    expect(screen.getByText('Development')).toBeInTheDocument();
    expect(screen.queryByText('未连接到壁垒服务')).not.toBeInTheDocument();
  });

  it('shows a not-connected alert with a generic hint when Desktop reports no connection', async () => {
    mock.getShellInfo.mockResolvedValue({
      desktopVersion: '1',
      environment: 'Test',
      connected: false,
    });
    mock.getServerInfo.mockRejectedValue(new ApiError(-32010, '无法连接壁垒服务', null));

    renderPage();

    expect(await screen.findByText('未连接到壁垒服务')).toBeInTheDocument();
    expect(screen.getByText('正在尝试重新连接…')).toBeInTheDocument();
  });

  it('shows the reason from the latest connection.changed event', async () => {
    mock.getServerInfo.mockResolvedValue({
      productVersion: '0.1.0',
      apiVersion: 1,
      environment: 'Development',
      startedAtUtc: '2026-11-04T00:00:00Z',
      uptimeSeconds: 1,
    });
    renderPage();
    expect(await screen.findByText('0.1.0')).toBeInTheDocument();

    emit({ connected: false, reason: '版本不一致' });

    expect(await screen.findByText('未连接到壁垒服务')).toBeInTheDocument();
    expect(screen.getByText('版本不一致')).toBeInTheDocument();
  });

  it('returns to the server info once the connection is restored', async () => {
    mock.getServerInfo.mockResolvedValue({
      productVersion: '0.1.0',
      apiVersion: 1,
      environment: 'Development',
      startedAtUtc: '2026-11-04T00:00:00Z',
      uptimeSeconds: 1,
    });
    renderPage();
    expect(await screen.findByText('0.1.0')).toBeInTheDocument();
    emit({ connected: false, reason: '与壁垒服务的连接已断开' });
    expect(await screen.findByText('未连接到壁垒服务')).toBeInTheDocument();

    emit({ connected: true });

    expect(await screen.findByText('0.1.0')).toBeInTheDocument();
    expect(screen.queryByText('未连接到壁垒服务')).not.toBeInTheDocument();
  });
});
