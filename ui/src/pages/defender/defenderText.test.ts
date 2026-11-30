import { describe, expect, it } from 'vitest';
import { RpcErrorCodes } from '../../api/contracts.gen';
import { ApiError } from '../../api/errors';
import { errorText, formatElapsed, severityLabel, signatureAgeColor } from './defenderText';

const now = Date.parse('2026-11-30T12:00:00Z');
const daysAgo = (days: number) => new Date(now - days * 86_400_000).toISOString();

describe('signatureAgeColor', () => {
  it.each([
    [1, null],
    [3, null],
    [3.5, 'orange'],
    [7, 'orange'],
    [7.5, 'red'],
  ] as const)('%s days old → %s', (days, expected) => {
    expect(signatureAgeColor(daysAgo(days), now)).toBe(expected);
  });

  it('returns null when the update time is unknown', () => {
    expect(signatureAgeColor(null, now)).toBeNull();
  });
});

describe('severityLabel', () => {
  it.each([
    [0, '未知'],
    [1, '低'],
    [2, '中'],
    [3, '高'],
    [4, '严重'],
    [5, '严重'],
  ])('%s → %s', (id, label) => {
    expect(severityLabel(id)).toBe(label);
  });
});

describe('formatElapsed', () => {
  it('formats minutes and seconds', () => {
    expect(formatElapsed(new Date(now - 125_000).toISOString(), now)).toBe('02:05');
  });
});

describe('errorText', () => {
  it('uses the server message for Conflict', () => {
    expect(errorText(new ApiError(RpcErrorCodes.Conflict, '已有扫描正在进行', null))).toBe(
      '已有扫描正在进行',
    );
  });

  it('includes the correlation ID for other errors', () => {
    expect(errorText(new ApiError(RpcErrorCodes.InternalError, 'x', 'c42'))).toBe(
      '操作失败，请稍后再试（关联 ID：c42）',
    );
  });
});
