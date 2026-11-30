import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { apiClient } from '../api';
import type { DesktopPreferences } from '../api/shell';

const preferencesKey = ['preferences'];

/** Desktop 本地设置（不经过服务，不受服务端推送影响）。 */
export function usePreferences() {
  return useQuery({
    queryKey: preferencesKey,
    queryFn: () => apiClient.getPreferences(),
  });
}

export function useSetPreferences() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (preferences: DesktopPreferences) => apiClient.setPreferences(preferences),
    onSuccess: (saved) => {
      queryClient.setQueryData(preferencesKey, saved);
    },
  });
}
