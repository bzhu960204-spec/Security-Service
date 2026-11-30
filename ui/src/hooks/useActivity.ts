import { useInfiniteQuery, useQuery } from '@tanstack/react-query';
import { apiClient } from '../api';
import type { ActivityQuery } from '../api/contracts.gen';

/** 筛选条件：ActivityQuery 去掉分页字段（分页由钩子处理） */
export type ActivityFilter = Omit<ActivityQuery, 'beforeId' | 'limit'>;

export const activityPageSize = 50;

// 行为日志不受任何推送主题影响（api/notifications.ts）：切换筛选或重新打开页面时重新查询
const sysmonStatusStaleTimeMs = 60_000;

/** Sysmon 的检测结果（按需只读查询）。 */
export function useSysmonStatus() {
  return useQuery({
    queryKey: ['sysmonStatus'],
    queryFn: () => apiClient.getSysmonStatus(),
    staleTime: sysmonStatusStaleTimeMs,
  });
}

/** 进程启动记录，按 id 倒序的键集分页。 */
export function useProcessActivity(filter: ActivityFilter, enabled = true) {
  return useInfiniteQuery({
    queryKey: ['activity', 'process', filter],
    queryFn: ({ pageParam }) =>
      apiClient.queryProcessActivity({ ...filter, beforeId: pageParam, limit: activityPageSize }),
    initialPageParam: null as number | null,
    getNextPageParam: (lastPage) => lastPage.nextBeforeId ?? undefined,
    enabled,
  });
}

/** 网络连接记录，按 id 倒序的键集分页。 */
export function useNetworkActivity(filter: ActivityFilter, enabled = true) {
  return useInfiniteQuery({
    queryKey: ['activity', 'network', filter],
    queryFn: ({ pageParam }) =>
      apiClient.queryNetworkActivity({ ...filter, beforeId: pageParam, limit: activityPageSize }),
    initialPageParam: null as number | null,
    getNextPageParam: (lastPage) => lastPage.nextBeforeId ?? undefined,
    enabled,
  });
}
