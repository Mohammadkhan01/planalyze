export function isOverdue(dueDateUtc: string | null, done: boolean, now = Date.now()): boolean {
  return !done && !!dueDateUtc && new Date(dueDateUtc).getTime() < now;
}

/** Converts an ISO timestamp into the yyyy-MM-dd value an <input type="date"> expects (local time). */
export function toDateInputValue(iso: string | null): string {
  if (!iso) return '';
  const d = new Date(iso);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
}

/** Converts a yyyy-MM-dd value into an ISO timestamp at the end of that local day. */
export function fromDateInputValue(value: string): string | null {
  if (!value) return null;
  const [y, m, d] = value.split('-').map(Number);
  return new Date(y, m - 1, d, 23, 59, 0).toISOString();
}
