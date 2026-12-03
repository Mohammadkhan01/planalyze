import { addDays, ageParts, chartPoints, daysBetween, gestationDays } from './animal-format';

describe('animal formatting helpers', () => {
  it('words an age as months for the young and years for the old', () => {
    expect(ageParts(null)).toBeNull();
    expect(ageParts(0)).toEqual({ unit: 'under-month', n: 0 });
    expect(ageParts(7)).toEqual({ unit: 'months', n: 7 });
    expect(ageParts(36)).toEqual({ unit: 'years', n: 3 });
    expect(ageParts(30)).toEqual({ unit: 'years', n: 2.5 });
  });

  it('uses the right carrying time for each species', () => {
    expect(gestationDays('Cattle')).toBe(283);
    expect(gestationDays('Goat')).toBe(150);
  });

  it('adds days across month ends', () => {
    expect(addDays('2026-01-30', 3)).toBe('2026-02-02');
    expect(addDays('2026-03-01', -1)).toBe('2026-02-28');
  });

  it('counts the days between two dates', () => {
    expect(daysBetween('2026-01-01', '2026-01-31')).toBe(30);
    expect(daysBetween('2026-02-01', '2026-01-01')).toBe(-31);
  });

  it('draws no line for fewer than two weighings and keeps points inside the box', () => {
    expect(chartPoints([{ date: '2026-01-01', kg: 100 }], 300, 100)).toBe('');
    const points = chartPoints([{ date: '2026-02-01', kg: 120 }, { date: '2026-01-01', kg: 100 }], 300, 100)
      .split(' ')
      .map((p) => p.split(',').map(Number));
    expect(points).toHaveLength(2);
    expect(points[0][0]).toBeLessThan(points[1][0]);
    expect(points[0][1]).toBeGreaterThan(points[1][1]);
    for (const [x, y] of points) {
      expect(x).toBeGreaterThanOrEqual(0);
      expect(x).toBeLessThanOrEqual(300);
      expect(y).toBeGreaterThanOrEqual(0);
      expect(y).toBeLessThanOrEqual(100);
    }
  });
});
