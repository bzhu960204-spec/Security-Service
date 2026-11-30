import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { apiClient } from '../api';
import type { ComplianceReportInfo } from '../api/contracts.gen';

export const complianceQueryKey = ['compliance'] as const;

/** 最新的合规报告（从未检查过为 null）；收到 ComplianceChanged 推送时刷新（api/notifications.ts）。 */
export function useComplianceReport() {
  return useQuery({
    queryKey: complianceQueryKey,
    queryFn: () => apiClient.getComplianceReport(),
  });
}

/** 立即运行一次合规检查，成功后把新报告写回查询缓存。 */
export function useRunComplianceCheck() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => apiClient.runComplianceCheck(),
    onSuccess: (report) => {
      queryClient.setQueryData<ComplianceReportInfo | null>(complianceQueryKey, report);
    },
  });
}
