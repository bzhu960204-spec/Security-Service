import { ReloadOutlined } from '@ant-design/icons';
import {
  Alert,
  Button,
  Card,
  Collapse,
  Empty,
  Flex,
  Space,
  Spin,
  Statistic,
  Switch,
  Tag,
  Tooltip,
  Typography,
} from 'antd';
import dayjs from 'dayjs';
import { useState, type CSSProperties } from 'react';
import { RpcErrorCodes, type ComplianceCheckInfo } from '../../api/contracts.gen';
import { ApiError } from '../../api/errors';
import { useComplianceReport, useRunComplianceCheck } from '../../hooks/useCompliance';
import { useNow } from '../../hooks/useNow';
import { ComplianceItemActions } from './ComplianceItemActions';
import { ComplianceStatusIcon } from './ComplianceStatusIcon';
import {
  categoryLabels,
  countByStatus,
  formatRelativeTime,
  groupChecks,
  needsAttention,
  overallTitle,
  severityColors,
  severityLabels,
  statusColors,
  statusLabels,
  statusOrder,
} from './complianceText';

/** 合规检查页（T1.5）：展示服务端的检查结果与“重新检查”；一键修复由 T1.6 加入 ComplianceItemActions。 */
export function CompliancePage() {
  const report = useComplianceReport();
  const run = useRunComplianceCheck();
  const now = useNow();
  const [onlyAttention, setOnlyAttention] = useState(false);

  if (report.isPending) {
    return <Spin />;
  }

  if (report.isError) {
    return (
      <Alert
        type="error"
        showIcon
        message={report.error instanceof ApiError ? report.error.message : '无法读取合规结果'}
      />
    );
  }

  const runAlert = run.isError ? (
    <Alert
      type={
        run.error instanceof ApiError && run.error.code === RpcErrorCodes.RateLimited
          ? 'warning'
          : 'error'
      }
      showIcon
      closable
      onClose={() => run.reset()}
      message={run.error instanceof ApiError ? run.error.message : '检查失败，请稍后再试'}
    />
  ) : null;

  const runCheck = () => run.mutate();

  if (report.data === null) {
    return (
      <Space orientation="vertical" size="large" style={{ width: '100%' }}>
        {runAlert}
        <Empty description="尚未检查">
          <Button type="primary" loading={run.isPending} onClick={runCheck}>
            立即检查
          </Button>
        </Empty>
      </Space>
    );
  }

  const { collectedAt, overall, checks } = report.data;
  const counts = countByStatus(checks);
  const visible = onlyAttention ? checks.filter((check) => needsAttention(check.status)) : checks;
  const groups = groupChecks(visible);
  const expanded = groups
    .filter((group) => group.checks.some((check) => needsAttention(check.status)))
    .map((group) => group.category);

  return (
    <Space orientation="vertical" size="large" style={{ width: '100%' }}>
      {runAlert}
      <Card>
        <Flex align="center" gap={16} wrap>
          <ComplianceStatusIcon status={overall} size={48} />
          <div style={{ flex: 1 }}>
            <Typography.Title level={3} style={{ margin: 0 }}>
              {overallTitle(overall, counts)}
            </Typography.Title>
            <Typography.Text type="secondary">
              检查时间：
              <Tooltip title={dayjs(collectedAt).format('YYYY-MM-DD HH:mm:ss')}>
                <span>{formatRelativeTime(collectedAt, now)}</span>
              </Tooltip>
            </Typography.Text>
          </div>
          <Button icon={<ReloadOutlined />} loading={run.isPending} onClick={runCheck}>
            重新检查
          </Button>
        </Flex>
      </Card>

      <Card size="small">
        <Flex gap={48} wrap>
          {statusOrder.map((status) => (
            <Statistic
              key={status}
              title={statusLabels[status]}
              value={counts[status]}
              styles={{ content: { color: statusColors[status] } }}
            />
          ))}
        </Flex>
      </Card>

      <Flex justify="flex-end" align="center" gap={8}>
        <Switch checked={onlyAttention} onChange={setOnlyAttention} aria-label="只看不达标" />
        <Typography.Text>只看不达标</Typography.Text>
      </Flex>

      {groups.length === 0 ? (
        <Empty description="没有不达标的项目" />
      ) : (
        <Collapse
          // 新报告或切换筛选后，按“有不达标项的组展开”重新初始化
          key={`${collectedAt}|${onlyAttention}`}
          defaultActiveKey={expanded}
          items={groups.map((group) => ({
            key: group.category,
            label: <GroupLabel label={categoryLabels[group.category]} checks={group.checks} />,
            children: (
              <div role="list">
                {group.checks.map((check) => (
                  <ComplianceItem key={check.id} check={check} />
                ))}
              </div>
            ),
          }))}
        />
      )}
    </Space>
  );
}

function GroupLabel({ label, checks }: { label: string; checks: ComplianceCheckInfo[] }) {
  const fail = checks.filter((check) => check.status === 'Fail').length;
  const warning = checks.filter((check) => check.status === 'Warning').length;
  return (
    <Space>
      <span>{label}</span>
      {fail > 0 && <Tag color="red">{fail} 项不达标</Tag>}
      {warning > 0 && <Tag color="orange">{warning} 项注意</Tag>}
    </Space>
  );
}

function ComplianceItem({ check }: { check: ComplianceCheckInfo }) {
  const attention = needsAttention(check.status);
  return (
    <Flex role="listitem" aria-label={check.title} gap={12} align="flex-start" style={itemStyle}>
      <ComplianceStatusIcon status={check.status} />
      <Flex vertical gap={4} style={{ flex: 1 }}>
        <Space>
          <Typography.Text strong>{check.title}</Typography.Text>
          {attention && (
            <Tag color={severityColors[check.severity]}>{severityLabels[check.severity]}</Tag>
          )}
        </Space>
        <Typography.Text type="secondary">{check.detail}</Typography.Text>
        {attention && check.recommendation && (
          <Typography.Text type="warning">建议：{check.recommendation}</Typography.Text>
        )}
      </Flex>
      <ComplianceItemActions check={check} />
    </Flex>
  );
}

const itemStyle: CSSProperties = { padding: '12px 0', borderBottom: '1px solid #f0f0f0' };
