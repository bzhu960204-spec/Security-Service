import { useQuery } from '@tanstack/react-query';
import { apiClient } from '../api';

/** 功能及其模式与运行状态；收到 FeaturesChanged 推送时刷新（api/notifications.ts）。 */
export function useFeatures() {
  return useQuery({
    queryKey: ['features'],
    queryFn: () => apiClient.getFeatures(),
  });
}
