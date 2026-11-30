import { useQuery } from '@tanstack/react-query';
import { apiClient } from '../api';

/** 顶部横幅和设置页共用；每 10 秒刷新（T0.12）。 */
export function useSafetyStatus() {
  return useQuery({
    queryKey: ['safetyStatus'],
    queryFn: () => apiClient.getSafetyStatus(),
    refetchInterval: 10_000,
  });
}
