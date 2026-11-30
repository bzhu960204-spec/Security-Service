import { Alert, Card, Descriptions, Empty, Space, Table, Tag, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import dayjs from 'dayjs';
import { useState } from 'react';
import type { BootDegradationInfo, BootRecordInfo } from '../../api/contracts.gen';
import { ApiError } from '../../api/errors';
import { useBootPerformance } from '../../hooks/useBootPerformance';
import { BootTrendChart } from './BootTrendChart';
import { degradationKindLabels, formatSeconds } from './bootText';

/** 性能体检页：本卡只有“开机耗时”（T1.12）；M2 在下方增加资源历史。 */
export function PerformancePage() {
  return (
    <Space orientation="vertical" size="large" style={{ width: '100%' }}>
      <Typography.Title level={3} style={{ margin: 0 }}>
        性能体检
      </Typography.Title>
      <BootTimeCard />
    </Space>
  );
}

const degradationColumns: ColumnsType<BootDegradationInfo> = [
  {
    title: '类型',
    key: 'kind',
    render: (_, item) => <Tag>{degradationKindLabels[item.kind]}</Tag>,
  },
  {
    title: '名称',
    key: 'name',
    render: (_, item) =>
      item.friendlyName && item.friendlyName !== item.name ? (
        <span>
          {item.friendlyName} <Typography.Text type="secondary">（{item.name}）</Typography.Text>
        </span>
      ) : (
        item.name
      ),
  },
  {
    title: '拖慢时间',
    key: 'degradationTimeMs',
    render: (_, item) => formatSeconds(item.degradationTimeMs),
  },
];

function BootTimeCard() {
  const query = useBootPerformance();
  const [selectedIndex, setSelectedIndex] = useState(0);

  let content;
  if (query.isError) {
    const error = query.error;
    content = (
      <Alert
        type="error"
        showIcon
        message={error instanceof ApiError ? error.message : '无法读取开机耗时'}
      />
    );
  } else if (!query.data) {
    content = <Typography.Text type="secondary">正在读取…</Typography.Text>;
  } else if (!query.data.available) {
    content = (
      <Alert
        type="warning"
        showIcon
        message={`无法读取开机性能日志：${query.data.unavailableReason ?? '未知原因'}`}
      />
    );
  } else if (query.data.boots.length === 0) {
    content = <Empty description="开机性能日志中没有开机记录" />;
  } else {
    const boots = query.data.boots;
    const index = Math.min(selectedIndex, boots.length - 1);
    content = (
      <Space orientation="vertical" size="middle" style={{ width: '100%' }}>
        <BootTrendChart boots={boots} selectedIndex={index} onSelect={setSelectedIndex} />
        <BootDetail boot={boots[index]} latest={index === 0} />
      </Space>
    );
  }

  return (
    <Card title="开机耗时" style={{ maxWidth: 960 }}>
      <Space orientation="vertical" style={{ width: '100%' }}>
        {content}
        <Typography.Text type="secondary">
          数据来自 Windows 自带的开机性能诊断，只有开机明显变慢时才会记录拖慢原因。
        </Typography.Text>
      </Space>
    </Card>
  );
}

function BootDetail({ boot, latest }: { boot: BootRecordInfo | undefined; latest: boolean }) {
  if (!boot) {
    return null;
  }

  const started = dayjs(boot.bootStartedAt).format('YYYY-MM-DD HH:mm:ss');
  return (
    <Space orientation="vertical" style={{ width: '100%' }}>
      <Descriptions
        title={latest ? `最近一次开机（${started}）` : `${started} 的开机`}
        bordered
        size="small"
        column={3}
      >
        <Descriptions.Item label="总耗时">{formatSeconds(boot.bootTimeMs)}</Descriptions.Item>
        <Descriptions.Item label="主路径耗时">
          {formatSeconds(boot.mainPathBootTimeMs)}
        </Descriptions.Item>
        <Descriptions.Item label="开机后耗时">
          {formatSeconds(boot.postBootTimeMs)}
        </Descriptions.Item>
      </Descriptions>
      <Table
        rowKey={(item) => `${item.kind}:${item.name}`}
        columns={degradationColumns}
        dataSource={[...boot.degradations].sort(
          (a, b) => b.degradationTimeMs - a.degradationTimeMs,
        )}
        pagination={false}
        size="small"
        locale={{ emptyText: '本次开机没有记录到拖慢项' }}
      />
    </Space>
  );
}
