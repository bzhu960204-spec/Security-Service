import { Alert, Card, Space, Table, Tag, Typography } from 'antd';
import type { SafetySource } from '../../api/contracts.gen';
import { ApiError } from '../../api/errors';
import { useSafetyStatus } from '../../hooks/useSafetyStatus';
import { ceilingColors, ceilingLabels, sourceLabel } from '../../safety/safetyText';
import { FeaturesCard } from './FeaturesCard';
import { MutationsCard } from './MutationsCard';
import { NotificationsCard } from './NotificationsCard';

const columns = [
  {
    title: '来源',
    dataIndex: 'name',
    key: 'name',
    render: (name: string) => sourceLabel(name),
  },
  {
    title: '取值',
    dataIndex: 'ceiling',
    key: 'ceiling',
    render: (ceiling: SafetySource['ceiling']) =>
      ceiling ? <Tag color={ceilingColors[ceiling]}>{ceilingLabels[ceiling]}</Tag> : '未生效',
  },
  { title: '说明', dataIndex: 'detail', key: 'detail' },
];

/** 设置页：安全上限（T0.12）、功能与改动记录（T1.19）、通知（T1.13）。 */
export function SettingsPage() {
  return (
    <Space orientation="vertical" size="large" style={{ width: '100%' }}>
      <SafetyCard />
      <FeaturesCard />
      <MutationsCard />
      <NotificationsCard />
    </Space>
  );
}

function SafetyCard() {
  const status = useSafetyStatus();

  let content;
  if (status.isError) {
    const error = status.error;
    content = (
      <Alert
        type="error"
        showIcon
        message={error instanceof ApiError ? error.message : '无法读取安全状态'}
      />
    );
  } else if (!status.data) {
    content = <Typography.Text type="secondary">正在读取…</Typography.Text>;
  } else {
    const { ceiling, sources, panicInProgress, degradedMode } = status.data;
    content = (
      <Space direction="vertical" style={{ width: '100%' }}>
        <div>
          当前上限：<Tag color={ceilingColors[ceiling]}>{ceilingLabels[ceiling]}</Tag>
        </div>
        {panicInProgress && <Alert type="warning" showIcon message="紧急开关正在撤销改动" />}
        {degradedMode && (
          <Alert type="error" showIcon message="数据目录不受信任，服务处于降级模式" />
        )}
        <Table
          rowKey="name"
          columns={columns}
          dataSource={sources}
          pagination={false}
          size="small"
        />
        <Typography.Text type="secondary">
          上限取所有来源中最严格的一个；只有管理员写入的受信任机器配置文件能提高上限，修改后需重启服务。
        </Typography.Text>
      </Space>
    );
  }

  return (
    <Card title="安全上限" style={{ maxWidth: 960 }}>
      {content}
    </Card>
  );
}
