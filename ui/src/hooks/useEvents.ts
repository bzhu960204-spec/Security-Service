import { useEffect, useRef } from 'react';
import { useInfiniteQuery, useQuery } from '@tanstack/react-query';
import { apiClient } from '../api';
import type { EventQueryRequest } from '../api/contracts.gen';

/** 筛选条件：EventQueryRequest 去掉分页字段（分页由 useEvents 处理） */
export type EventsFilter = Omit<EventQueryRequest, 'beforeId' | 'limit'>;

export const eventPageSize = 50;

/** 安全事件，按 id 倒序的键集分页；收到 EventsAppended 推送时刷新（api/notifications.ts）。 */
export function useEvents(filter: EventsFilter) {
  return useInfiniteQuery({
    queryKey: ['events', filter],
    queryFn: ({ pageParam }) =>
      apiClient.queryEvents({ ...filter, beforeId: pageParam, limit: eventPageSize }),
    initialPageParam: null as number | null,
    getNextPageParam: (lastPage) => lastPage.nextBeforeId ?? undefined,
  });
}

/** from 之后的事件数量（服务端要求不早于 90 天前）；收到 EventsAppended 推送时刷新。 */
export function useEventStats(from: string) {
  return useQuery({
    queryKey: ['eventStats', from],
    queryFn: () => apiClient.getEventStats({ from }),
  });
}

/** 收到 EventsAppended 推送时调用 listener（刷新由 api/notifications.ts 统一处理，这里只用于提示）。 */
export function useEventsAppended(listener: () => void): void {
  const listenerRef = useRef(listener);
  useEffect(() => {
    listenerRef.current = listener;
  }, [listener]);

  useEffect(
    () =>
      apiClient.onServerNotification((notification) => {
        if (notification.topic === 'EventsAppended') {
          listenerRef.current();
        }
      }),
    [],
  );
}
