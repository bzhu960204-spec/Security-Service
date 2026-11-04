import { useEffect } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { apiClient } from '../api';
import type { ShellInfo } from '../api/shell';

const queryKey = ['shellInfo'];

export function useShellInfo() {
  const queryClient = useQueryClient();

  useEffect(
    () =>
      apiClient.onConnectionChanged((state) => {
        queryClient.setQueryData<ShellInfo>(queryKey, (previous) =>
          previous ? { ...previous, connected: state.connected } : previous,
        );
        if (state.connected) {
          // 重新连上后立即刷新服务信息，不必等下一次轮询
          void queryClient.invalidateQueries({ queryKey: ['serverInfo'] });
        }
      }),
    [queryClient],
  );

  return useQuery({ queryKey, queryFn: () => apiClient.getShellInfo() });
}
