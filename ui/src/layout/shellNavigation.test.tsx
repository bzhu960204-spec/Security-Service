import { act, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';

const mock = vi.hoisted(() => ({ listeners: new Set<(path: string) => void>() }));

vi.mock('../api', async () => {
  const { MockApiClient } = await import('../api/mockClient');
  return {
    apiClient: Object.assign(new MockApiClient(), {
      onNavigate: (listener: (path: string) => void) => {
        mock.listeners.add(listener);
        return () => {
          mock.listeners.delete(listener);
        };
      },
    }),
  };
});

const { isAppRoute } = await import('./shellNavigation');
const { renderApp } = await import('../test/renderApp');

function navigateFromShell(path: string) {
  act(() => {
    for (const listener of mock.listeners) {
      listener(path);
    }
  });
}

describe('isAppRoute', () => {
  it.each(['/events', '/settings', '/'])('accepts the in-app route %s', (path) => {
    expect(isAppRoute(path)).toBe(true);
  });

  it.each([
    'events',
    '/no-such-page',
    '//evil.example/events',
    'https://evil.example/',
    'javascript:alert(1)',
    '',
    '/events?x=1',
  ])('rejects %s', (path) => {
    expect(isAppRoute(path)).toBe(false);
  });

  it('rejects non-string values', () => {
    expect(isAppRoute(null)).toBe(false);
    expect(isAppRoute({ path: '/events' })).toBe(false);
  });
});

describe('shell.navigate in AppLayout', () => {
  it('navigates to an in-app route requested by the shell', { timeout: 30_000 }, async () => {
    renderApp('/about');

    navigateFromShell('/events');

    expect(await screen.findByRole('tab', { name: '安全事件' })).toBeInTheDocument();
  });

  it('ignores external URLs and unknown routes', () => {
    renderApp('/defender');

    navigateFromShell('https://evil.example/');
    navigateFromShell('//evil.example');
    navigateFromShell('/no-such-page');

    expect(screen.getByText('病毒查杀：将在 M1/M2 中实现')).toBeInTheDocument();
  });
});
