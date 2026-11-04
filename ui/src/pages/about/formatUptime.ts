/** 把秒数格式化为“x 天 x 小时 x 分”，省略为 0 的高位单位；不足一分钟显示秒。 */
export function formatUptime(totalSeconds: number): string {
  const seconds = Math.max(0, Math.floor(totalSeconds));
  if (seconds < 60) {
    return `${seconds} 秒`;
  }

  const days = Math.floor(seconds / 86_400);
  const hours = Math.floor((seconds % 86_400) / 3_600);
  const minutes = Math.floor((seconds % 3_600) / 60);

  const parts: string[] = [];
  if (days > 0) {
    parts.push(`${days} 天`);
  }
  if (days > 0 || hours > 0) {
    parts.push(`${hours} 小时`);
  }
  parts.push(`${minutes} 分`);
  return parts.join(' ');
}
