import { describe, expect, it } from 'vitest';
import { formatUptime } from './formatUptime';

describe('formatUptime', () => {
  it.each([
    [0, '0 秒'],
    [59, '59 秒'],
    [3600, '1 小时 0 分'],
    [90_061, '1 天 1 小时 1 分'],
  ])('formats %i seconds as %s', (seconds, expected) => {
    expect(formatUptime(seconds)).toBe(expected);
  });
});
