import { EnterpriseType } from './models';

/** Age as a unit and a count, so the page can word it in the chosen language. */
export function ageParts(months: number | null | undefined): { unit: 'under-month' | 'months' | 'years'; n: number } | null {
  if (months === null || months === undefined || months < 0) return null;
  if (months < 1) return { unit: 'under-month', n: 0 };
  if (months < 24) return { unit: 'months', n: months };
  return { unit: 'years', n: Math.round((months / 12) * 10) / 10 };
}

/** How many days a female carries a calf or kid, used to show a due date from a breeding date. */
export function gestationDays(species: EnterpriseType): number {
  return species === 'Goat' ? 150 : 283;
}

export function addDays(iso: string, days: number): string {
  const [y, m, d] = iso.split('-').map(Number);
  const date = new Date(y, m - 1, d + days);
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
}

/** Whole days from one date to another (negative when `to` is earlier). */
export function daysBetween(from: string, to: string): number {
  const [fy, fm, fd] = from.split('-').map(Number);
  const [ty, tm, td] = to.split('-').map(Number);
  return Math.round((Date.UTC(ty, tm - 1, td) - Date.UTC(fy, fm - 1, fd)) / 86_400_000);
}

/** Points for a small line chart, scaled into a width x height box. Fewer than two weighings give no line. */
export function chartPoints(values: { date: string; kg: number }[], width: number, height: number, pad = 8): string {
  if (values.length < 2) return '';
  const sorted = [...values].sort((a, b) => a.date.localeCompare(b.date));
  const first = sorted[0].date;
  const span = Math.max(1, daysBetween(first, sorted[sorted.length - 1].date));
  const kgs = sorted.map((v) => v.kg);
  const min = Math.min(...kgs);
  const max = Math.max(...kgs);
  const range = max - min || 1;
  return sorted
    .map((v) => {
      const x = pad + (daysBetween(first, v.date) / span) * (width - pad * 2);
      const y = height - pad - ((v.kg - min) / range) * (height - pad * 2);
      return `${x.toFixed(1)},${y.toFixed(1)}`;
    })
    .join(' ');
}

/** Words an age such as "7 months" or "3 years" through the translator. */
export function ageText(parts: ReturnType<typeof ageParts>, t: (key: string, values?: Record<string, string | number>) => string): string {
  if (!parts) return '-';
  if (parts.unit === 'under-month') return t('Under 1 month');
  const n = parts.n;
  if (parts.unit === 'months') return t(parts.n === 1 ? '{n} month' : '{n} months', { n });
  return t(parts.n === 1 ? '{n} year' : '{n} years', { n });
}
