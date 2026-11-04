import { Alert, Descriptions, Spin } from 'antd';
import dayjs from 'dayjs';
import { ApiError } from '../../api/errors';
import { useConnectionState } from '../../hooks/useConnectionState';
import { useServerInfo } from '../../hooks/useServerInfo';
import { useShellInfo } from '../../hooks/useShellInfo';
import { formatUptime } from './formatUptime';

export function AboutPage() {
  const server = useServerInfo();
  const shell = useShellInfo();
  const connection = useConnectionState();

  if (connection.connected === false) {
    return (
      <Alert
        type="warning"
        showIcon
        message="未连接到壁垒服务"
        description={connection.reason ?? '正在尝试重新连接…'}
      />
    );
  }

  if (server.isPending) {
    return <Spin />;
  }

  if (server.isError) {
    const error = server.error;
    return (
      <Alert
        type="error"
        showIcon
        message={error instanceof ApiError ? error.message : '发生未知错误'}
        description={
          error instanceof ApiError && error.correlationId
            ? `关联 ID：${error.correlationId}`
            : undefined
        }
      />
    );
  }

  const info = server.data;
  const connectionText = shell.data ? (shell.data.connected ? '已连接' : '未连接') : '—';

  return (
    <Descriptions title="关于壁垒" bordered column={1}>
      <Descriptions.Item label="产品版本">{info.productVersion}</Descriptions.Item>
      <Descriptions.Item label="接口版本">{info.apiVersion}</Descriptions.Item>
      <Descriptions.Item label="运行环境">{info.environment}</Descriptions.Item>
      <Descriptions.Item label="启动时间">
        {dayjs(info.startedAtUtc).format('YYYY-MM-DD HH:mm:ss')}
      </Descriptions.Item>
      <Descriptions.Item label="运行时长">{formatUptime(info.uptimeSeconds)}</Descriptions.Item>
      <Descriptions.Item label="服务连接">{connectionText}</Descriptions.Item>
    </Descriptions>
  );
}
