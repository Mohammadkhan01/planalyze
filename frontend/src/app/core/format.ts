const number = new Intl.NumberFormat('en-IN', { minimumFractionDigits: 0, maximumFractionDigits: 2 });
const dateFormat = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric' });

export function taka(value: number | null | undefined): string {
  if (value === null || value === undefined) return '-';
  return `${value < 0 ? '-' : ''}৳${number.format(Math.abs(value))}`;
}

export function plain(value: number | null | undefined): string {
  return value === null || value === undefined ? '-' : number.format(value);
}

export function toIso(date: Date): string {
  const y = date.getFullYear();
  const m = String(date.getMonth() + 1).padStart(2, '0');
  const d = String(date.getDate()).padStart(2, '0');
  return `${y}-${m}-${d}`;
}

export function today(): string {
  return toIso(new Date());
}

export function monthStart(): string {
  const now = new Date();
  return toIso(new Date(now.getFullYear(), now.getMonth(), 1));
}

export function niceDate(iso: string | null | undefined): string {
  if (!iso) return '-';
  const [y, m, d] = iso.split('-').map(Number);
  return dateFormat.format(new Date(y, m - 1, d));
}

export function newId(): string {
  return crypto.randomUUID();
}

export function categoryLabel(key: string): string {
  return key.replace(/([a-z])([A-Z])/g, '$1 $2');
}
