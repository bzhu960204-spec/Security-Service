import { useQuery } from '@tanstack/react-query';
import { apiClient } from '../api';

export const bootPerformanceCount = 10;

// 服务端缓存 10 分钟，开机记录也不会在运行期间变化
const staleTimeMs = 10 * 60 * 1000;

/** 最近几次开机的耗时（按需只读查询）；不受任何推送主题影响（api/notifications.ts）。 */
export function useBootPerformance(count: number = bootPerformanceCount) {
  return useQuery({
    queryKey: ['bootPerformance', count],
    queryFn: () => apiClient.getBootPerformance({ count }),
    staleTime: staleTimeMs,
  });
}
