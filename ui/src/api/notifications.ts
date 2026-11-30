import { useEffect } from 'react';
import { useQueryClient, type QueryKey } from '@tanstack/react-query';
import { apiClient } from '.';
import type { NotificationTopic } from './contracts.gen';

/**
 * 服务端推送主题 → 需要失效的查询键（ADR-0009 §4：推送只是提示，收到后重新查询）。
 * 查询键按前缀匹配，例如 ['events'] 同时使 ['events', 筛选条件] 失效。其他主题由后续卡片登记。
 * ['bootPerformance']（T1.12）不受任何主题影响：开机记录只在重启后变化。
 * ['sysmonStatus']、['activity']（T1.11）不受任何主题影响：行为日志量大、没有推送主题，切换筛选或重新打开页面时重新查询。
 */
export const topicQueryKeys: Partial<Record<NotificationTopic, readonly QueryKey[]>> = {
  SafetyChanged: [['safetyStatus']],
  FeaturesChanged: [['features']],
  EventsAppended: [['events'], ['eventStats'], ['mutations'], ['defender', 'threats']],
  DefenderChanged: [['defender']],
  ComplianceChanged: [['compliance']],
};

/** 在 AppLayout 中调用一次 */
export function useServerNotifications(): void {
  const queryClient = useQueryClient();

  useEffect(
    () =>
      apiClient.onServerNotification((notification) => {
        for (const queryKey of topicQueryKeys[notification.topic] ?? []) {
          void queryClient.invalidateQueries({ queryKey });
        }
      }),
    [queryClient],
  );
}
