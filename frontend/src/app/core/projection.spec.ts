import { describe, expect, it } from 'vitest';
import { CycleOutlook, DailyOperations } from './models';
import { addDays, buildProjection } from './projection';

const cycle = (over: Partial<CycleOutlook>): CycleOutlook => ({
  cycleId: 'c1', name: 'Fish', enterprise: 'Fish', unitName: 'Pond 1', startDate: '2026-06-01', daysRunning: 10,
  expectedEndDate: '2026-06-20', daysRemaining: 10, pastExpectedEnd: false, expectedRevenue: 2000,
  costToday: 70, avgDailyCost: 70, costTrendPercent: null, costToDate: 700, revenueToDate: 0, profitToDate: -700,
  projectedCost: 1400, projectedRevenue: 2000, projectedProfit: 600, projectedMarginPercent: 30, status: 'OnTrack', ...over,
});

const ops = (cycles: CycleOutlook[], days = 14): DailyOperations => ({
  farmId: 'f', date: '2026-06-10', costToday: 0, idleCostToday: 0, paidToday: 0, revenueToday: 0, avgDailyCost: 0,
  monthCost: 0, monthRevenue: 0, monthProfit: 0, projectedProfit: null, cyclesWithForecast: cycles.length, cycles,
  last14Days: Array.from({ length: days }, (_, i) => ({ date: addDays('2026-06-10', i - days + 1), cost: 50, revenue: 0 })),
});

describe('buildProjection', () => {
  it('walks back from today and projects each cycle to its end date', () => {
    const p = buildProjection(ops([cycle({})]));
    expect(p.points).toHaveLength(14 + 10);
    expect(p.points[13].value).toBe(-700);
    expect(p.points[12].value).toBe(-650);
    expect(p.endValue).toBe(600);
    expect(p.status).toBe('breaksEven');
    expect(p.daysToProfit).toBe(10);
    expect(p.profitDate).toBe('2026-06-20');
  });

  it('reports a cycle already in profit', () => {
    const p = buildProjection(ops([cycle({ profitToDate: 300, costToDate: 700, revenueToDate: 1000 })]));
    expect(p.status).toBe('inProfit');
    expect(p.daysToProfit).toBeNull();
  });

  it('says so when the forecast never reaches profit', () => {
    const p = buildProjection(ops([cycle({ projectedRevenue: 900, projectedProfit: -500 })]));
    expect(p.status).toBe('noBreakEven');
    expect(p.endValue).toBe(-500);
  });

  it('shows history only when no cycle has a forecast', () => {
    const p = buildProjection(ops([cycle({ expectedEndDate: null, daysRemaining: null, projectedCost: null, projectedRevenue: null })]));
    expect(p.status).toBe('noForecast');
    expect(p.points.every((x) => !x.projected)).toBe(true);
    expect(p.unforecastCycles).toBe(1);
  });

  it('lands the remaining sales on the first day for a cycle past its expected end', () => {
    const p = buildProjection(ops([cycle({ daysRemaining: 0, pastExpectedEnd: true })]));
    expect(p.daysToProfit).toBe(1);
  });
});
