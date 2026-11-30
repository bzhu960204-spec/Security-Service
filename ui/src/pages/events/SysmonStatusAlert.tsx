import { Alert, Space, Typography } from 'antd';
import type { SysmonStatusInfo } from '../../api/contracts.gen';
import {
  installHint,
  otherConfigHint,
  runningRecommendedText,
  stoppedHint,
  unknownConfigHint,
  untrustedHint,
} from './activityText';

function CopyableCommand({ command }: { command: string }) {
  return (
    <Typography.Text code copyable={{ text: command, tooltips: ['复制命令', '已复制'] }}>
      {command}
    </Typography.Text>
  );
}

function WithCommand({ hint, command }: { hint: string; command: string }) {
  return (
    <Space orientation="vertical" size={4}>
      <span>{hint}</span>
      <CopyableCommand command={command} />
    </Space>
  );
}

/** Sysmon 状态提示（ADR-0012 §1）。壁垒不执行 Sysmon：只显示由用户自己在管理员终端执行的命令，不提供操作按钮。 */
export function SysmonStatusAlert({ status }: { status: SysmonStatusInfo }) {
  switch (status.state) {
    case 'NotInstalled':
      return (
        <Alert
          type="info"
          showIcon
          message={<WithCommand hint={installHint} command={status.installCommand} />}
        />
      );
    case 'Untrusted':
      return <Alert type="error" showIcon message={untrustedHint} />;
    case 'Stopped':
      return <Alert type="warning" showIcon message={stoppedHint} />;
    case 'Running':
      return status.config === 'Recommended' ? (
        <Alert type="success" showIcon message={runningRecommendedText(status)} />
      ) : (
        <Alert
          type="info"
          showIcon
          message={
            <WithCommand
              hint={status.config === 'Other' ? otherConfigHint : unknownConfigHint}
              command={status.updateConfigCommand}
            />
          }
        />
      );
  }
}
