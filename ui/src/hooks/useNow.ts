import { useEffect, useState } from 'react';

/** 当前时间（毫秒），每 intervalMs 刷新一次；用于“n 分钟前”之类的相对时间。 */
export function useNow(intervalMs = 30_000): number {
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), intervalMs);
    return () => clearInterval(timer);
  }, [intervalMs]);

  return now;
}
