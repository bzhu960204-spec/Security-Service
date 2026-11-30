import { Tag, Tooltip } from 'antd';
import { useSafetyStatus } from '../hooks/useSafetyStatus';
import { ceilingColors, ceilingLabels } from './safetyText';

/** 顶部安全状态横幅（ADR-0004 §2：界面顶部必须一直显示当前上限）。 */
export function SafetyBanner() {
  const status = useSafetyStatus();

  if (!status.data || status.isError) {
    return <Tag>安全状态：未知</Tag>;
  }

  const { ceiling, sources } = status.data;
  const tag = <Tag color={ceilingColors[ceiling]}>{ceilingLabels[ceiling]}</Tag>;
  if (ceiling !== 'Off') {
    return tag;
  }

  // 悬停显示使上限为 Off 的来源说明
  const reasons = sources
    .filter((source) => source.ceiling === 'Off')
    .map((source) => source.detail);
  return <Tooltip title={reasons.join('；')}>{tag}</Tooltip>;
}
