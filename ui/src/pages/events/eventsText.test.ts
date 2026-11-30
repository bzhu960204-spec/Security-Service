import { describe, expect, it } from 'vitest';
import { categoryLabel, eventCategories, outcomeLabels } from './eventsText';

describe('eventsText', () => {
  it('names every server event category in Chinese, in the card order', () => {
    expect(eventCategories.map((item) => [item.value, item.label])).toEqual([
      ['system', '系统'],
      ['audit', '审计'],
      ['mutation', '改动'],
      ['defender', '病毒查杀'],
      ['compliance', '合规'],
      ['autostart', '启动项'],
      ['activity', '行为日志'],
    ]);
  });

  it('shows an unknown category as is', () => {
    expect(categoryLabel('defender')).toBe('病毒查杀');
    expect(categoryLabel('future')).toBe('future');
  });

  it('names every outcome in Chinese', () => {
    expect(outcomeLabels).toEqual({
      Observed: '观察到',
      Allowed: '已允许',
      Blocked: '已拦截',
      Simulated: '只记录',
      Reverted: '已撤销',
      Failed: '失败',
    });
  });
});
