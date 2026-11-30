import { Alert, Button, Card, Popconfirm, Space, Table, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import dayjs from 'dayjs';
import type { MutationInfo } from '../../api/contracts.gen';
import { ApiError } from '../../api/errors';
import { useAdminCommand } from '../../hooks/useAdminCommand';
import { useMutations } from '../../hooks/useMutations';
import { mutationKindLabels, mutationStatusLabels } from './settingsText';

/** 改动记录卡片：可撤销的改动经 UAC 管理员命令撤销（撤销在任何安全上限下都允许，ADR-0004 §4）。 */
export function MutationsCard() {
  const mutations = useMutations();
  const { run, running } = useAdminCommand();

  const columns: ColumnsType<MutationInfo> = [
    {
      title: '时间',
      dataIndex: 'createdAt',
      key: 'createdAt',
      render: (createdAt: string) => dayjs(createdAt).format('YYYY-MM-DD HH:mm:ss'),
    },
    { title: '功能', dataIndex: 'feature', key: 'feature' },
    {
      title: '类型',
      key: 'kind',
      render: (_, mutation) => mutationKindLabels[mutation.kind],
    },
    { title: '说明', dataIndex: 'description', key: 'description' },
    {
      title: '状态',
      key: 'status',
      render: (_, mutation) => mutationStatusLabels[mutation.status],
    },
    {
      title: '操作',
      key: 'actions',
      render: (_, mutation) =>
        mutation.revertible ? (
          <Popconfirm
            title="撤销这条改动？"
            description="需要管理员权限"
            okText="确定"
            cancelText="取消"
            onConfirm={() => void run({ command: 'RevertMutation', mutationId: mutation.id })}
          >
            <Button size="small" disabled={running}>
              撤销
            </Button>
          </Popconfirm>
        ) : null,
    },
  ];

  let content;
  if (mutations.isError) {
    const error = mutations.error;
    content = (
      <Alert
        type="error"
        showIcon
        message={error instanceof ApiError ? error.message : '无法读取改动记录'}
      />
    );
  } else if (!mutations.data) {
    content = <Typography.Text type="secondary">正在读取…</Typography.Text>;
  } else {
    const items = mutations.data.pages.flatMap((page) => page.items);
    content = (
      <Space orientation="vertical" style={{ width: '100%' }}>
        <Table
          rowKey="id"
          columns={columns}
          dataSource={items}
          pagination={false}
          size="small"
          locale={{ emptyText: '没有改动记录' }}
        />
        {mutations.hasNextPage && (
          <Button
            onClick={() => void mutations.fetchNextPage()}
            loading={mutations.isFetchingNextPage}
          >
            加载更多
          </Button>
        )}
      </Space>
    );
  }

  return (
    <Card title="改动记录" style={{ maxWidth: 960 }}>
      {content}
    </Card>
  );
}
