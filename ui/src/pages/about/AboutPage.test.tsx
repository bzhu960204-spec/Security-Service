import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { ApiError } from '../../api/errors';

vi.mock('../../api', () => ({
  apiClient: {
    getShellInfo: () =>
      Promise.resolve({ desktopVersion: '1', environment: 'Test', connected: true }),
    getServerInfo: () => Promise.reject(new ApiError(-32010, '无法连接壁垒服务', 'corr-123')),
    onConnectionChanged: () => () => undefined,
  },
}));

const { AboutPage } = await import('./AboutPage');

describe('AboutPage', () => {
  it('shows the error message and correlation id when the request fails', async () => {
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

    render(
      <QueryClientProvider client={queryClient}>
        <AboutPage />
      </QueryClientProvider>,
    );

    expect(await screen.findByText('无法连接壁垒服务')).toBeInTheDocument();
    expect(screen.getByText(/corr-123/)).toBeInTheDocument();
  });
});
