import type { SafetyCeiling } from '../api/contracts.gen';

export const ceilingLabels: Record<SafetyCeiling, string> = {
  Off: '已完全禁用',
  ObserveOnly: '只记录模式',
  Full: '完全保护',
};

export const ceilingColors: Record<SafetyCeiling, string> = {
  Off: 'red',
  ObserveOnly: 'orange',
  Full: 'green',
};

const sourceLabels: Record<string, string> = {
  Baseline: '默认基线',
  TrustedFile: '机器配置文件',
  EnvironmentVariable: '环境变量 BULWARK_SAFETY_CEILING',
  HostProfile: '主机类型（公司电脑）',
  PanicFlag: '紧急开关标记',
  RuntimePanic: '紧急开关（本次运行）',
  UntrustedDataRoot: '数据目录不受信任',
};

/** 未知来源原样显示 */
export function sourceLabel(name: string): string {
  return sourceLabels[name] ?? name;
}
