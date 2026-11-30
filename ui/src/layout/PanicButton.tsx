import { Button, Popconfirm } from 'antd';
import { useAdminCommand } from '../hooks/useAdminCommand';

/** 顶部栏的紧急开关（ADR-0004 §4）。在任何安全上限下都可用。 */
export function PanicButton() {
  const { run, running } = useAdminCommand();

  return (
    <Popconfirm
      title="紧急开关"
      description="将完全禁用壁垒并撤销其做过的全部改动，需要管理员权限"
      okText="确定"
      cancelText="取消"
      okButtonProps={{ danger: true }}
      onConfirm={() => void run({ command: 'Panic' })}
    >
      <Button type="primary" danger loading={running}>
        紧急开关
      </Button>
    </Popconfirm>
  );
}
