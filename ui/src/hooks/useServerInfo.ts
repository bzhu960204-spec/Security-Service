import { useQuery } from '@tanstack/react-query';
import { apiClient } from '../api';

export function useServerInfo() {
  return useQuery({
    queryKey: ['serverInfo'],
    queryFn: () => apiClient.getServerInfo(),
    refetchInterval: 5000,
  });
}
