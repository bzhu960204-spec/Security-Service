import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { apiClient } from '../api';
import type { DefenderScanKind, DefenderStatusInfo } from '../api/contracts.gen';

// 前缀 ['defender'] 同时覆盖状态与威胁：DefenderChanged 推送使两者都失效（api/notifications.ts）
export const defenderQueryKey = ['defender'] as const;
export const defenderStatusQueryKey = ['defender', 'status'] as const;
export const defenderThreatsQueryKey = ['defender', 'threats'] as const;

export const defenderStatusIntervalMs = 10_000;
export const defenderBusyIntervalMs = 3_000;

/** 有扫描在进行时每 3 秒刷新，否则每 10 秒。 */
export function defenderStatusRefetchInterval(status: DefenderStatusInfo | undefined): number {
  return status?.currentScan ? defenderBusyIntervalMs : defenderStatusIntervalMs;
}

export function useDefenderStatus() {
  return useQuery({
    queryKey: defenderStatusQueryKey,
    queryFn: () => apiClient.getDefenderStatus(),
    refetchInterval: (query) => defenderStatusRefetchInterval(query.state.data),
  });
}

/** 威胁记录；收到 DefenderChanged 或 EventsAppended 推送时刷新。 */
export function useDefenderThreats() {
  return useQuery({
    queryKey: defenderThreatsQueryKey,
    queryFn: () => apiClient.getDefenderThreats(),
  });
}

/** 快速 / 全盘扫描；结束后（无论成败）重新读取状态。 */
export function useStartDefenderScan() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (kind: DefenderScanKind) => apiClient.startDefenderScan({ kind }),
    onSettled: () => queryClient.invalidateQueries({ queryKey: defenderStatusQueryKey }),
  });
}

export function useUpdateDefenderSignatures() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => apiClient.updateDefenderSignatures(),
    onSettled: () => queryClient.invalidateQueries({ queryKey: defenderStatusQueryKey }),
  });
}
