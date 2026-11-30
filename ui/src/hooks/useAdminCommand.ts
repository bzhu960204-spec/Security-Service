import { useCallback, useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { message } from 'antd';
import { apiClient } from '../api';
import type {
  AdminCommand,
  AdminCommandOutcome,
  AdminCommandRequest,
  AdminCommandResult,
} from '../api/contracts.gen';
import { ApiError } from '../api/errors';

/** 只需写出命令用到的字段，其余字段补 null（桥接器要求未用到的字段为 null） */
export type AdminCommandInput = { command: AdminCommand } & Partial<
  Omit<AdminCommandRequest, 'command'>
>;

export const outcomeMessages: Record<Exclude<AdminCommandOutcome, 'Succeeded'>, string> = {
  Cancelled: '已取消',
  Denied: '需要管理员权限',
  ServiceUnavailable: '无法连接壁垒服务',
  PartiallySucceeded: '部分完成，请查看详情',
  Failed: '操作失败，详细信息见日志',
};

export const succeededMessage = '操作已完成';

// 结果只表示命令执行得如何，详细内容重新查询（ADR-0009 §5.2）
const queriesToRefresh = [['safetyStatus'], ['features'], ['mutations']];

function showOutcome(outcome: AdminCommandOutcome): void {
  switch (outcome) {
    case 'Succeeded':
      void message.success(succeededMessage);
      break;
    case 'Cancelled':
      void message.info(outcomeMessages.Cancelled);
      break;
    case 'PartiallySucceeded':
      void message.warning(outcomeMessages.PartiallySucceeded);
      break;
    default:
      void message.error(outcomeMessages[outcome]);
  }
}

/** 经 UAC 执行管理员命令；结果非 Succeeded 时给出中文提示。 */
export function useAdminCommand() {
  const queryClient = useQueryClient();
  const [running, setRunning] = useState(false);

  const run = useCallback(
    async (input: AdminCommandInput): Promise<AdminCommandResult | null> => {
      setRunning(true);
      try {
        const result = await apiClient.runAdminCommand({
          feature: null,
          mode: null,
          checkId: null,
          mutationId: null,
          changeId: null,
          ...input,
        });
        showOutcome(result.outcome);
        if (result.outcome === 'Succeeded' || result.outcome === 'PartiallySucceeded') {
          for (const queryKey of queriesToRefresh) {
            void queryClient.invalidateQueries({ queryKey });
          }
        }
        return result;
      } catch (error) {
        void message.error(error instanceof ApiError ? error.message : outcomeMessages.Failed);
        return null;
      } finally {
        setRunning(false);
      }
    },
    [queryClient],
  );

  return { run, running };
}
