import { Alert, Card, Space, Switch, Typography } from 'antd';
import { ApiError } from '../../api/errors';
import { usePreferences, useSetPreferences } from '../../hooks/usePreferences';

/** 系统通知开关：Desktop 本地设置（desktop.json），不经过服务。 */
export function NotificationsCard() {
  const preferences = usePreferences();
  const setPreferences = useSetPreferences();

  let content;
  if (preferences.isError) {
    const error = preferences.error;
    content = (
      <Alert
        type="error"
        showIcon
        message={error instanceof ApiError ? error.message : '无法读取通知设置'}
      />
    );
  } else if (!preferences.data) {
    content = <Typography.Text type="secondary">正在读取…</Typography.Text>;
  } else {
    content = (
      <Space orientation="vertical" style={{ width: '100%' }}>
        <Space>
          <Switch
            aria-label="安全事件系统通知"
            checked={preferences.data.notificationsEnabled}
            loading={setPreferences.isPending}
            onChange={(checked) => setPreferences.mutate({ notificationsEnabled: checked })}
          />
          <span>安全事件系统通知</span>
        </Space>
        <Typography.Text type="secondary">
          出现警告或严重级别的安全事件时弹出系统通知（主窗口关闭时也会弹出），每分钟最多 3
          条；点击通知打开日志报表。
        </Typography.Text>
        {setPreferences.isError && (
          <Alert
            type="error"
            showIcon
            message={
              setPreferences.error instanceof ApiError
                ? setPreferences.error.message
                : '保存通知设置失败'
            }
          />
        )}
      </Space>
    );
  }

  return (
    <Card title="通知" style={{ maxWidth: 960 }}>
      {content}
    </Card>
  );
}
