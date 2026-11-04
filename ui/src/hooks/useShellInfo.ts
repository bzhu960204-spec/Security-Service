import { useEffect } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { apiClient } from '../api';
import type { ShellInfo } from '../api/shell';

const queryKey = ['shellInfo'];

export function useShellInfo() {
  const queryClient = useQueryClient();

  useEffect(
    () =>
      apiClient.onConnectionChanged((connected) => {
        queryClient.setQueryData<ShellInfo>(queryKey, (previous) =>
          previous ? { ...previous, connected } : previous,
        );
      }),
    [queryClient],
  );

  return useQuery({ queryKey, queryFn: () => apiClient.getShellInfo() });
}
