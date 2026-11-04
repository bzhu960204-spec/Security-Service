import { useEffect, useState } from 'react';
import { apiClient } from '../api';
import { useShellInfo } from './useShellInfo';

/** connected 在首次取得 Desktop 信息之前为 undefined；reason 只在未连接时有值 */
export function useConnectionState(): { connected: boolean | undefined; reason: string | null } {
  const shell = useShellInfo();
  const [reason, setReason] = useState<string | null>(null);

  useEffect(
    () =>
      apiClient.onConnectionChanged((state) => {
        setReason(state.connected ? null : (state.reason ?? null));
      }),
    [],
  );

  return { connected: shell.data?.connected, reason };
}
