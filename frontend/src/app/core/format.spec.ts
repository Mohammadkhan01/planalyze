import { categoryLabel, niceDate, plain, setFormatLanguage, taka, timeOfDay, toIso } from './format';

describe('format helpers', () => {
  it('formats taka with Indian digit grouping and keeps the sign in front', () => {
    expect(taka(1234567.5)).toBe('৳12,34,567.50');
    expect(taka(-500)).toBe('-৳500');
    expect(taka(0)).toBe('৳0');
    expect(taka(null)).toBe('-');
  });

  it('formats plain numbers and dates without timezone drift', () => {
    expect(plain(1500)).toBe('1,500');
    expect(niceDate('2026-06-01')).toBe('1 Jun 2026');
    expect(niceDate(null)).toBe('-');
    expect(toIso(new Date(2026, 0, 5))).toBe('2026-01-05');
  });

  it('turns category keys into readable labels', () => {
    expect(categoryLabel('NonFarm')).toBe('Non Farm');
    expect(categoryLabel('Feed')).toBe('Feed');
  });

  it('shows times without Latin AM/PM in Bangla', () => {
    setFormatLanguage('bn');
    try {
      expect(timeOfDay('2026-11-29T07:06:00Z')).not.toMatch(/\b(AM|PM)\b/i);
      expect(timeOfDay(null)).toBe('-');
    } finally {
      setFormatLanguage('en');
    }
  });
});
