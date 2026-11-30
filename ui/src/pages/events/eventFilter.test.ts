import dayjs from 'dayjs';
import { describe, expect, it } from 'vitest';
import { defaultSelection, toEventsFilter, type EventsFilterSelection } from './eventFilter';

// 本地时间 2026-11-30 15:30
const now = dayjs(new Date(2026, 10, 30, 15, 30, 0));

function convert(patch: Partial<EventsFilterSelection>) {
  return toEventsFilter({ ...defaultSelection, ...patch }, now);
}

describe('toEventsFilter', () => {
  it('defaults to the last 7 days, all categories and all severities', () => {
    expect(toEventsFilter(defaultSelection, now)).toEqual({
      from: now.subtract(7, 'day').toISOString(),
      to: null,
      category: null,
      minSeverity: null,
    });
  });

  it('starts today at local midnight', () => {
    expect(convert({ timeRange: 'today' }).from).toBe(
      new Date(2026, 10, 30, 0, 0, 0).toISOString(),
    );
  });

  it('goes back 30 days for the 30-day range', () => {
    expect(convert({ timeRange: '30d' })).toMatchObject({
      from: now.subtract(30, 'day').toISOString(),
      to: null,
    });
  });

  it('covers whole days for a custom range', () => {
    const filter = convert({
      timeRange: 'custom',
      customRange: [dayjs(new Date(2026, 10, 1, 12)), dayjs(new Date(2026, 10, 3, 9))],
    });

    expect(filter.from).toBe(new Date(2026, 10, 1, 0, 0, 0, 0).toISOString());
    expect(filter.to).toBe(new Date(2026, 10, 3, 23, 59, 59, 999).toISOString());
  });

  it('does not limit the time when the custom range is not chosen yet', () => {
    expect(convert({ timeRange: 'custom', customRange: null })).toMatchObject({
      from: null,
      to: null,
    });
  });

  it.each([
    ['all', null],
    ['warning', 'Warning'],
    ['critical', 'Critical'],
  ] as const)('maps severity %s to minSeverity %s', (severity, minSeverity) => {
    expect(convert({ severity }).minSeverity).toBe(minSeverity);
  });

  it('passes the selected category through', () => {
    expect(convert({ category: 'autostart' }).category).toBe('autostart');
  });
});
