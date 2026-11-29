import { CycleOutlook, DailyOperations } from './models';

export interface ProjectionPoint {
  date: string;
  value: number;
  projected: boolean;
}

export type ProjectionStatus = 'inProfit' | 'breaksEven' | 'noBreakEven' | 'noForecast';

export interface Projection {
  points: ProjectionPoint[];
  /** Index of today's point; everything after it is a projection. */
  todayIndex: number;
  todayValue: number;
  endValue: number;
  status: ProjectionStatus;
  /** Days from today until the running total first reaches zero, when it is below zero today. */
  daysToProfit: number | null;
  profitDate: string | null;
  forecastCycles: number;
  unforecastCycles: number;
}

const MAX_HORIZON = 365;

export function addDays(iso: string, days: number): string {
  const [y, m, d] = iso.split('-').map(Number);
  const date = new Date(y, m - 1, d + days);
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
}

function hasForecast(c: CycleOutlook): boolean {
  return c.expectedEndDate !== null && c.daysRemaining !== null && c.projectedCost !== null && c.projectedRevenue !== null;
}

/**
 * Running profit of the cycles that are active on the report date, with the recent 14 days behind it and a projection ahead.
 * History is anchored on today's true level (profit to date of the running cycles) and walked backwards through the daily
 * net. The future adds each forecast cycle's remaining daily cost until its expected end, and its remaining sales on that day.
 */
export function buildProjection(ops: DailyOperations): Projection {
  const level = ops.cycles.reduce((sum, c) => sum + c.profitToDate, 0);
  const nets = ops.last14Days.map((p) => p.revenue - p.cost);

  const points: ProjectionPoint[] = [];
  let running = level;
  for (let i = ops.last14Days.length - 1; i >= 0; i--) {
    points.unshift({ date: ops.last14Days[i].date, value: round(running), projected: false });
    running -= nets[i];
  }
  const todayIndex = Math.max(0, points.length - 1);
  if (points.length === 0) points.push({ date: ops.date, value: round(level), projected: false });

  const forecast = ops.cycles.filter(hasForecast);
  const unforecast = ops.cycles.length - forecast.length;
  const base = {
    todayIndex,
    todayValue: round(level),
    forecastCycles: forecast.length,
    unforecastCycles: unforecast,
  };

  if (forecast.length === 0) {
    return { ...base, points, endValue: round(level), status: 'noForecast', daysToProfit: null, profitDate: null };
  }

  const remaining = (c: CycleOutlook) => Math.max(0, c.daysRemaining ?? 0);
  const horizon = Math.min(MAX_HORIZON, Math.max(1, ...forecast.map(remaining)));

  let value = level;
  let daysToProfit: number | null = null;
  for (let k = 1; k <= horizon; k++) {
    for (const c of forecast) {
      const rem = remaining(c);
      const dailyCost = rem > 0 ? Math.max(0, (c.projectedCost ?? 0) - c.costToDate) / rem : 0;
      if (k <= rem) value -= dailyCost;
      if (k === Math.max(1, rem)) value += Math.max(0, (c.projectedRevenue ?? 0) - c.revenueToDate);
    }
    points.push({ date: addDays(ops.date, k), value: round(value), projected: true });
    if (daysToProfit === null && level < 0 && value >= 0) daysToProfit = k;
  }

  const status: ProjectionStatus = level >= 0 ? 'inProfit' : daysToProfit !== null ? 'breaksEven' : 'noBreakEven';
  return {
    ...base,
    points,
    endValue: round(value),
    status,
    daysToProfit,
    profitDate: daysToProfit === null ? null : addDays(ops.date, daysToProfit),
  };
}

function round(value: number): number {
  return Math.round(value * 100) / 100;
}
