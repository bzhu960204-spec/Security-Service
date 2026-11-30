import {
  CloudDownloadOutlined,
  SafetyCertificateOutlined,
  ScanOutlined,
  ThunderboltOutlined,
} from '@ant-design/icons';
import {
  Alert,
  Button,
  Card,
  Descriptions,
  Flex,
  Space,
  Spin,
  Table,
  Tag,
  Tooltip,
  Typography,
  message,
  type TableColumnsType,
} from 'antd';
import dayjs from 'dayjs';
import type { ReactNode } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import {
  RpcErrorCodes,
  type DefenderScanKind,
  type DefenderStatusInfo,
  type DefenderThreatInfo,
  type MutationResult,
} from '../../api/contracts.gen';
import { ApiError } from '../../api/errors';
import { useAdminCommand } from '../../hooks/useAdminCommand';
import {
  defenderStatusQueryKey,
  useDefenderStatus,
  useDefenderThreats,
  useStartDefenderScan,
  useUpdateDefenderSignatures,
} from '../../hooks/useDefender';
import { useNow } from '../../hooks/useNow';
import { useSafetyStatus } from '../../hooks/useSafetyStatus';
import { formatRelativeTime } from '../compliance/complianceText';
import {
  adminRequiredText,
  disabledByCeilingText,
  errorText,
  formatElapsed,
  onOffLabel,
  operationLabels,
  protectionState,
  resultMessages,
  severityColor,
  severityLabel,
  signatureAgeColor,
} from './defenderText';

function showResult(result: MutationResult): void {
  switch (result.disposition) {
    case 'Applied':
      void message.success(resultMessages.Applied);
      break;
    case 'Skipped':
      void message.warning(resultMessages.Skipped);
      break;
    case 'Simulated':
      void message.info(resultMessages.Simulated);
      break;
    default:
      void message.error(result.message ?? resultMessages.Failed);
  }
}

function showError(error: unknown): void {
  if (
    error instanceof ApiError &&
    (error.code === RpcErrorCodes.RateLimited || error.code === RpcErrorCodes.Conflict)
  ) {
    void message.warning(error.message);
  } else {
    void message.error(errorText(error));
  }
}

/** 病毒查杀页（T1.3）：Defender 状态、扫描与更新、威胁列表。不提供威胁处置。 */
export function DefenderPage() {
  const status = useDefenderStatus();
  const safety = useSafetyStatus();
  const off = safety.data?.ceiling === 'Off';

  return (
    <Space orientation="vertical" size="large" style={{ width: '100%' }}>
      <Card title="防护状态">
        {status.isPending ? (
          <Spin />
        ) : status.isError ? (
          <Alert
            type="error"
            showIcon
            message={
              status.error instanceof ApiError ? status.error.message : '无法读取 Defender 状态'
            }
          />
        ) : (
          <StatusSection status={status.data} />
        )}
      </Card>
      <Card title="操作">
        <ActionsSection status={status.data} off={off} />
      </Card>
      <Card title="威胁记录">
        <ThreatsSection />
      </Card>
    </Space>
  );
}

function TimeText({ iso, now, empty }: { iso: string | null; now: number; empty: string }) {
  if (iso === null) {
    return <Typography.Text type="secondary">{empty}</Typography.Text>;
  }
  return (
    <span>
      {formatRelativeTime(iso, now)}（{dayjs(iso).format('YYYY-MM-DD HH:mm')}）
    </span>
  );
}

function StatusSection({ status }: { status: DefenderStatusInfo }) {
  const now = useNow();
  const state = protectionState(status);
  const protection = (
    <Space orientation="vertical" size={0}>
      <Tag color={state.color} data-testid="protection-state">
        {state.label}
      </Tag>
      {state.detail && <Typography.Text type="secondary">{state.detail}</Typography.Text>}
    </Space>
  );

  if (!status.available) {
    return (
      <Descriptions
        column={1}
        items={[{ key: 'state', label: '防护状态', children: protection }]}
      />
    );
  }

  const ageColor = signatureAgeColor(status.signatureLastUpdated, now);
  const signatureTime = (
    <Typography.Text
      data-testid="signature-age"
      type={ageColor === 'red' ? 'danger' : ageColor === 'orange' ? 'warning' : undefined}
    >
      <TimeText iso={status.signatureLastUpdated} now={now} empty="未知" />
    </Typography.Text>
  );

  return (
    <Descriptions
      column={{ xs: 1, md: 2 }}
      items={[
        { key: 'state', label: '防护状态', children: protection, span: 'filled' },
        {
          key: 'realtime',
          label: '实时保护',
          children: onOffLabel(status.realTimeProtectionEnabled),
        },
        { key: 'behavior', label: '行为监控', children: onOffLabel(status.behaviorMonitorEnabled) },
        { key: 'tamper', label: '防篡改保护', children: onOffLabel(status.isTamperProtected) },
        { key: 'engine', label: '引擎版本', children: status.engineVersion ?? '未知' },
        { key: 'signature', label: '病毒库版本', children: status.signatureVersion ?? '未知' },
        { key: 'signatureTime', label: '病毒库更新时间', children: signatureTime },
        {
          key: 'quick',
          label: '上次快速扫描',
          children: <TimeText iso={status.quickScanEndTime} now={now} empty="从未扫描" />,
        },
        {
          key: 'full',
          label: '上次全盘扫描',
          children: <TimeText iso={status.fullScanEndTime} now={now} empty="从未扫描" />,
        },
      ]}
    />
  );
}

function ActionButton({
  disabledReason,
  tooltip,
  children,
  ...props
}: {
  disabledReason: string | null;
  tooltip?: string;
  icon: ReactNode;
  loading: boolean;
  onClick: () => void;
  children: ReactNode;
}) {
  return (
    <Tooltip title={disabledReason ?? tooltip}>
      <Button {...props} disabled={disabledReason !== null}>
        {children}
      </Button>
    </Tooltip>
  );
}

function ActionsSection({ status, off }: { status: DefenderStatusInfo | undefined; off: boolean }) {
  const now = useNow(1_000);
  const queryClient = useQueryClient();
  const scan = useStartDefenderScan();
  const update = useUpdateDefenderSignatures();
  const admin = useAdminCommand();

  const currentScan = status?.currentScan ?? null;
  const currentUpdate = status?.currentUpdate ?? null;
  const unavailable = status !== undefined && !status.available ? 'Defender 不可用' : null;
  const scanningText = currentScan
    ? `正在进行${operationLabels[currentScan.operation]}扫描，已用时 ${formatElapsed(currentScan.startedAt, now)}`
    : null;

  const baseReason = off ? disabledByCeilingText : unavailable;
  const scanReason = baseReason ?? scanningText;
  const updateReason = baseReason ?? (currentUpdate ? '正在更新病毒库' : null);

  const startScan = (kind: DefenderScanKind) =>
    scan.mutate(kind, { onSuccess: showResult, onError: showError });
  const startUpdate = () => update.mutate(undefined, { onSuccess: showResult, onError: showError });
  const startCustomScan = async () => {
    const result = await admin.run({ command: 'DefenderCustomScan' });
    if (result?.outcome === 'Succeeded') {
      void queryClient.invalidateQueries({ queryKey: defenderStatusQueryKey });
    }
  };

  return (
    <Space orientation="vertical" size="middle" style={{ width: '100%' }}>
      <Flex gap={8} wrap>
        <ActionButton
          icon={<ThunderboltOutlined />}
          disabledReason={scanReason}
          loading={scan.isPending && scan.variables === 'Quick'}
          onClick={() => startScan('Quick')}
        >
          快速扫描
        </ActionButton>
        <ActionButton
          icon={<ScanOutlined />}
          disabledReason={scanReason}
          loading={scan.isPending && scan.variables === 'Full'}
          onClick={() => startScan('Full')}
        >
          全盘扫描
        </ActionButton>
        <ActionButton
          icon={<SafetyCertificateOutlined />}
          disabledReason={scanReason}
          tooltip={adminRequiredText}
          loading={admin.running}
          onClick={() => void startCustomScan()}
        >
          自定义扫描…
        </ActionButton>
        <ActionButton
          icon={<CloudDownloadOutlined />}
          disabledReason={updateReason}
          loading={update.isPending}
          onClick={startUpdate}
        >
          更新病毒库
        </ActionButton>
      </Flex>
      {scanningText && <Alert type="info" showIcon message={scanningText} />}
      {currentUpdate && <Alert type="info" showIcon message="正在更新病毒库" />}
    </Space>
  );
}

const threatColumns: TableColumnsType<DefenderThreatInfo> = [
  {
    title: '时间',
    dataIndex: 'detectedAt',
    key: 'detectedAt',
    render: (value: string) => dayjs(value).format('YYYY-MM-DD HH:mm'),
  },
  { title: '名称', dataIndex: 'threatName', key: 'threatName' },
  {
    title: '严重程度',
    dataIndex: 'severityId',
    key: 'severityId',
    render: (value: number) => <Tag color={severityColor(value)}>{severityLabel(value)}</Tag>,
  },
  {
    title: '处理结果',
    dataIndex: 'actionTaken',
    key: 'actionTaken',
    render: (value: string | null) => value ?? '未知',
  },
  {
    title: '仍处于活动状态',
    dataIndex: 'isActive',
    key: 'isActive',
    render: (value: boolean) => (value ? <Tag color="red">是</Tag> : <Tag>否</Tag>),
  },
];

function ThreatsSection() {
  const threats = useDefenderThreats();

  if (threats.isError) {
    return (
      <Alert
        type="error"
        showIcon
        message={threats.error instanceof ApiError ? threats.error.message : '无法读取威胁记录'}
      />
    );
  }

  return (
    <Space orientation="vertical" style={{ width: '100%' }}>
      <Table<DefenderThreatInfo>
        rowKey="threatId"
        size="small"
        loading={threats.isPending}
        columns={threatColumns}
        dataSource={threats.data ?? []}
        pagination={false}
        locale={{ emptyText: '没有威胁记录' }}
      />
      <Typography.Text type="secondary">
        出于隐私保护，涉及的文件只对管理员显示：可在管理员命令提示符中运行 bulwark-cli defender
        threats 查看。
      </Typography.Text>
    </Space>
  );
}
