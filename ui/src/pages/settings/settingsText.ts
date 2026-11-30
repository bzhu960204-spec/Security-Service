import type {
  FeatureMode,
  FeatureState,
  MutationKindValue,
  MutationStatusValue,
} from '../../api/contracts.gen';

export const featureModes: readonly FeatureMode[] = ['Disabled', 'Audit', 'Learn', 'Enforce'];

export const featureModeLabels: Record<FeatureMode, string> = {
  Disabled: '禁用',
  Audit: '只记录',
  Learn: '学习',
  Enforce: '拦截',
};

export const featureStateLabels: Record<FeatureState, string> = {
  Disabled: '未运行',
  Running: '运行中',
  Faulted: '故障',
  Stopping: '正在停止',
};

export const featureStateColors: Record<FeatureState, string> = {
  Disabled: 'default',
  Running: 'green',
  Faulted: 'red',
  Stopping: 'orange',
};

export const mutationKindLabels: Record<MutationKindValue, string> = {
  Intercept: '拦截',
  Remediate: '修复',
  Operate: '操作',
};

export const mutationStatusLabels: Record<MutationStatusValue, string> = {
  Pending: '进行中',
  Applied: '已生效',
  Failed: '失败',
  Unknown: '状态未知',
  Reverted: '已撤销',
  RevertFailed: '撤销失败',
};
