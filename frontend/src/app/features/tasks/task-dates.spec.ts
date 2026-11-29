import { fromDateInputValue, isOverdue, toDateInputValue } from './task-dates';

describe('task dates', () => {
  it('round-trips a date input value through ISO', () => {
    expect(toDateInputValue(fromDateInputValue('2026-03-09'))).toBe('2026-03-09');
  });

  it('handles empty values', () => {
    expect(fromDateInputValue('')).toBeNull();
    expect(toDateInputValue(null)).toBe('');
  });

  it('flags only unfinished, past-due tasks as overdue', () => {
    const now = Date.parse('2026-01-10T12:00:00Z');
    expect(isOverdue('2026-01-09T12:00:00Z', false, now)).toBe(true);
    expect(isOverdue('2026-01-09T12:00:00Z', true, now)).toBe(false);
    expect(isOverdue('2026-01-11T12:00:00Z', false, now)).toBe(false);
    expect(isOverdue(null, false, now)).toBe(false);
  });
});
