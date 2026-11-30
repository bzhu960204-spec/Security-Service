import { useInfiniteQuery } from '@tanstack/react-query';
import { apiClient } from '../api';

export const mutationPageSize = 50;

/** 改动记录，按 id 倒序的键集分页；收到 EventsAppended 推送时刷新（api/notifications.ts）。 */
export function useMutations() {
  return useInfiniteQuery({
    queryKey: ['mutations'],
    queryFn: ({ pageParam }) =>
      apiClient.queryMutations({ beforeId: pageParam, limit: mutationPageSize }),
    initialPageParam: null as number | null,
    getNextPageParam: (lastPage) => lastPage.nextBeforeId ?? undefined,
  });
}
