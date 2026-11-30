import {
  CheckCircleFilled,
  CloseCircleFilled,
  ExclamationCircleFilled,
  MinusCircleFilled,
  QuestionCircleFilled,
} from '@ant-design/icons';
import type { CSSProperties } from 'react';
import type { ComplianceStatusValue } from '../../api/contracts.gen';
import { statusColors, statusLabels } from './complianceText';

const icons = {
  Pass: CheckCircleFilled,
  Warning: ExclamationCircleFilled,
  Fail: CloseCircleFilled,
  NotApplicable: MinusCircleFilled,
  Unknown: QuestionCircleFilled,
} as const;

interface ComplianceStatusIconProps {
  status: ComplianceStatusValue;
  size?: number;
}

/** 状态图标：Pass 绿、Warning 橙、Fail 红、NotApplicable 灰、Unknown 灰色问号。 */
export function ComplianceStatusIcon({ status, size = 20 }: ComplianceStatusIconProps) {
  const Icon = icons[status];
  const style: CSSProperties = { color: statusColors[status], fontSize: size };
  return <Icon aria-label={statusLabels[status]} style={style} />;
}
