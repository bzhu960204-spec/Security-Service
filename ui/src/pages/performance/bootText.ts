import type { BootDegradationKindValue } from '../../api/contracts.gen';

export const degradationKindLabels: Record<BootDegradationKindValue, string> = {
  Application: '应用',
  Driver: '驱动',
  Service: '服务',
  Other: '其他',
};

/** 毫秒 → “12.3 秒” */
export function formatSeconds(milliseconds: number): string {
  return `${(milliseconds / 1000).toFixed(1)} 秒`;
}
