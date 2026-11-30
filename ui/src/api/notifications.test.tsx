import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, renderHook } from '@testing-library/react';
import type { ReactNode } from 'react';
import { describe, expect, it, vi } from 'vitest';
import type { ServerNotification } from './contracts.gen';

const mock = vi.hoisted(() => ({
  listeners: new Set<(notification: ServerNotification) => void>(),
}));

vi.mock('.', () => ({
  apiClient: {
    onServerNotification: (listener: (notification: ServerNotification) => void) => {
      mock.listeners.add(listener);
      return () => {
        mock.listeners.delete(listener);
      };
    },
  },
}));

const { useServerNotifications } = await import('./notifications');

function setup() {
  const queryClient = new QueryClient();
  const invalidate = vi.spyOn(queryClient, 'invalidateQueries').mockResolvedValue();
  const wrapper = ({ children }: { children: ReactNode }) => (
    <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
  );
  const hook = renderHook(() => useServerNotifications(), { wrapper });
  return { invalidate, hook };
}

function emit(notification: ServerNotification) {
  act(() => {
    for (const listener of mock.listeners) {
      listener(notification);
    }
  });
}

function invalidatedKeys(invalidate: ReturnType<typeof setup>['invalidate']) {
  return invalidate.mock.calls.map(([filters]) => filters?.queryKey);
}

describe('useServerNotifications', () => {
  it('invalidates the safety status on SafetyChanged', () => {
    const { invalidate } = setup();

    emit({ topic: 'SafetyChanged', maxSeverity: null });

    expect(invalidatedKeys(invalidate)).toEqual([['safetyStatus']]);
  });

  it('invalidates the feature list on FeaturesChanged', () => {
    const { invalidate } = setup();

    emit({ topic: 'FeaturesChanged', maxSeverity: null });

    expect(invalidatedKeys(invalidate)).toEqual([['features']]);
  });

  it('invalidates events, event stats, mutations and Defender threats on EventsAppended', () => {
    const { invalidate } = setup();

    emit({ topic: 'EventsAppended', maxSeverity: 'Critical' });

    expect(invalidatedKeys(invalidate)).toEqual([
      ['events'],
      ['eventStats'],
      ['mutations'],
      ['defender', 'threats'],
    ]);
  });

  it('invalidates all Defender queries on DefenderChanged', () => {
    const { invalidate } = setup();

    emit({ topic: 'DefenderChanged', maxSeverity: null });

    expect(invalidatedKeys(invalidate)).toEqual([['defender']]);
  });

  it('invalidates the compliance report on ComplianceChanged', () => {
    const { invalidate } = setup();

    emit({ topic: 'ComplianceChanged', maxSeverity: null });

    expect(invalidatedKeys(invalidate)).toEqual([['compliance']]);
  });

  it('ignores topics that no card has registered yet', () => {
    const { invalidate } = setup();

    emit({ topic: 'AutostartChanged', maxSeverity: null });

    expect(invalidate).not.toHaveBeenCalled();
  });

  it('unsubscribes on unmount', () => {
    const { hook } = setup();
    expect(mock.listeners.size).toBe(1);

    hook.unmount();

    expect(mock.listeners.size).toBe(0);
  });
});
