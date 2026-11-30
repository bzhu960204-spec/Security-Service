import type { FC } from 'react';
import type { ComplianceCheckInfo } from '../../api/contracts.gen';

export interface ComplianceItemActionsProps {
  check: ComplianceCheckInfo;
}

/** 每项右侧的操作区域。T1.5 中为空；T1.6 在这里加入“一键修复”按钮。 */
export const ComplianceItemActions: FC<ComplianceItemActionsProps> = () => null;
