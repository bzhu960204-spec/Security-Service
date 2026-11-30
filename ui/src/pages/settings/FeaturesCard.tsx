import { Alert, Button, Card, Select, Space, Table, Tag, Tooltip, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import type { FeatureInfo, FeatureMode } from '../../api/contracts.gen';
import { ApiError } from '../../api/errors';
import { useAdminCommand } from '../../hooks/useAdminCommand';
import { useFeatures } from '../../hooks/useFeatures';
import {
  featureModeLabels,
  featureModes,
  featureStateColors,
  featureStateLabels,
} from './settingsText';

/** 功能卡片：模式与运行状态；修改模式、重新启动经 UAC 管理员命令（ADR-0009 §5.2）。 */
export function FeaturesCard() {
  const features = useFeatures();
  const { run, running } = useAdminCommand();

  // 安全上限为 Off 时也可用：管理员可以在完全禁用状态下调整配置
  const columns: ColumnsType<FeatureInfo> = [
    {
      title: '名称',
      key: 'name',
      render: (_, feature) => (
        <Space orientation="vertical" size={0}>
          <span>{feature.displayName}</span>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {feature.id}
          </Typography.Text>
        </Space>
      ),
    },
    {
      title: '配置模式',
      dataIndex: 'configuredMode',
      key: 'configuredMode',
      render: (mode: FeatureMode) => featureModeLabels[mode],
    },
    {
      title: '有效模式',
      key: 'effectiveMode',
      render: (_, feature) => {
        const label = featureModeLabels[feature.effectiveMode];
        return feature.effectiveMode === feature.configuredMode ? (
          label
        ) : (
          <Tooltip title="受安全上限限制">
            <Typography.Text underline>{label}</Typography.Text>
          </Tooltip>
        );
      },
    },
    {
      title: '状态',
      key: 'state',
      render: (_, feature) => (
        <Tag color={featureStateColors[feature.state]}>{featureStateLabels[feature.state]}</Tag>
      ),
    },
    {
      title: '最近错误',
      key: 'lastError',
      render: (_, feature) => feature.lastError ?? '—',
    },
    {
      title: '操作',
      key: 'actions',
      render: (_, feature) => (
        <Space>
          <Select<FeatureMode>
            aria-label={`修改 ${feature.displayName} 的模式`}
            placeholder="修改模式"
            value={null}
            size="small"
            style={{ width: 110 }}
            disabled={running}
            options={featureModes.map((mode) => ({
              value: mode,
              label: featureModeLabels[mode],
              disabled: mode === feature.configuredMode,
            }))}
            onChange={(mode) => void run({ command: 'SetFeatureMode', feature: feature.id, mode })}
          />
          <Button
            size="small"
            disabled={running || feature.state !== 'Faulted'}
            onClick={() => void run({ command: 'RestartFeature', feature: feature.id })}
          >
            重新启动
          </Button>
        </Space>
      ),
    },
  ];

  let content;
  if (features.isError) {
    const error = features.error;
    content = (
      <Alert
        type="error"
        showIcon
        message={error instanceof ApiError ? error.message : '无法读取功能列表'}
      />
    );
  } else if (!features.data) {
    content = <Typography.Text type="secondary">正在读取…</Typography.Text>;
  } else {
    content = (
      <Table
        rowKey="id"
        columns={columns}
        dataSource={features.data}
        pagination={false}
        size="small"
      />
    );
  }

  return (
    <Card title="功能" style={{ maxWidth: 960 }}>
      {content}
    </Card>
  );
}
