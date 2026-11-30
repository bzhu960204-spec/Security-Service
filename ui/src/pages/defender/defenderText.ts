import {
  RpcErrorCodes,
  type DefenderOperationKind,
  type DefenderStatusInfo,
  type MutationResult,
} from '../../api/contracts.gen';
import { ApiError } from '../../api/errors';

export type ProtectionTone = 'normal' | 'passive' | 'unavailable';

export interface ProtectionState {
  tone: ProtectionTone;
  color: string;
  label: string;
  detail: string | null;
}

/** Normal → 正在保护；被动模式（含 EDR 阻止模式）→ 另一款杀毒软件是主防护；其余 → 灰色并给出原因。 */
export function protectionState(status: DefenderStatusInfo): ProtectionState {
  if (!status.available) {
    return {
      tone: 'unavailable',
      color: 'default',
      label: '不可用',
      detail: status.unavailableReason ?? '无法读取 Defender 状态',
    };
  }

  const mode = status.amRunningMode ?? '';
  if (mode === 'Normal') {
    return { tone: 'normal', color: 'green', label: '正在保护', detail: null };
  }
  if (/passive|edr/i.test(mode)) {
    return {
      tone: 'passive',
      color: 'orange',
      label: '另一款杀毒软件正在作为主防护运行',
      detail: `Defender 运行模式：${mode}`,
    };
  }
  return {
    tone: 'unavailable',
    color: 'default',
    label: '不可用',
    detail: mode ? `Defender 运行模式：${mode}` : '无法确定 Defender 的运行模式',
  };
}

const dayMs = 86_400_000;

/** 病毒库年龄：超过 3 天橙色、超过 7 天红色；未超过或时间未知返回 null。 */
export function signatureAgeColor(
  lastUpdated: string | null,
  nowMs: number,
): 'orange' | 'red' | null {
  if (lastUpdated === null) {
    return null;
  }
  const time = Date.parse(lastUpdated);
  if (Number.isNaN(time)) {
    return null;
  }
  const age = nowMs - time;
  if (age > 7 * dayMs) {
    return 'red';
  }
  if (age > 3 * dayMs) {
    return 'orange';
  }
  return null;
}

/**
 * SeverityId → 中文。契约约定 1 低、2 中、3 高、4 严重；
 * Defender 实际也会返回 5 表示严重（MpClient 的 MP_THREAT_SEVERITY_SEVERE），一并按严重显示。
 */
export function severityLabel(severityId: number): string {
  switch (severityId) {
    case 1:
      return '低';
    case 2:
      return '中';
    case 3:
      return '高';
    case 4:
    case 5:
      return '严重';
    default:
      return '未知';
  }
}

export function severityColor(severityId: number): string {
  switch (severityId) {
    case 2:
      return 'gold';
    case 3:
      return 'orange';
    case 4:
    case 5:
      return 'red';
    default:
      return 'default';
  }
}

export const operationLabels: Record<DefenderOperationKind, string> = {
  QuickScan: '快速',
  FullScan: '全盘',
  CustomScan: '自定义',
  SignatureUpdate: '病毒库更新',
};

/** 已用时间 mm:ss（超过 1 小时时分钟数继续累加）。 */
export function formatElapsed(startedAt: string, nowMs: number): string {
  const started = Date.parse(startedAt);
  const totalSeconds = Number.isNaN(started)
    ? 0
    : Math.max(0, Math.floor((nowMs - started) / 1000));
  const minutes = Math.floor(totalSeconds / 60);
  const seconds = totalSeconds % 60;
  return `${String(minutes).padStart(2, '0')}:${String(seconds).padStart(2, '0')}`;
}

export function onOffLabel(value: boolean | null): string {
  if (value === null) {
    return '未知';
  }
  return value ? '已开启' : '已关闭';
}

export const disabledByCeilingText = '壁垒已完全禁用';
export const adminRequiredText = '需要管理员权限';
export const resultMessages: Record<MutationResult['disposition'], string> = {
  Applied: '已开始',
  Skipped: '壁垒已完全禁用，未执行',
  Simulated: '只记录模式：没有真正执行',
  Failed: '操作失败',
};

/** RateLimited / Conflict 显示服务端消息；其他错误显示通用提示（含关联 ID）。 */
export function errorText(error: unknown): string {
  if (
    error instanceof ApiError &&
    (error.code === RpcErrorCodes.RateLimited || error.code === RpcErrorCodes.Conflict)
  ) {
    return error.message;
  }
  const correlationId = error instanceof ApiError ? error.correlationId : null;
  return correlationId
    ? `操作失败，请稍后再试（关联 ID：${correlationId}）`
    : '操作失败，请稍后再试';
}
