const TITLES = new Set(['bepary', 'beparee', 'bepari', 'vai', 'bhai', 'mia', 'miah', 'sir', 'haji', 'md']);

/** Same rules as the server, so the hint on the Collect page agrees with the duplicate finder on the Buyers page. */
export function nameKey(name: string): string {
  return name
    .toLowerCase()
    .split(/[\s.,\-_]+/)
    .filter((w) => w && !TITLES.has(w))
    .join('');
}

export function lookAlike(a: string, b: string): boolean {
  const x = nameKey(a);
  const y = nameKey(b);
  if (!x || !y) return false;
  if (x === y) return true;
  const shortest = Math.min(x.length, y.length);
  if (shortest >= 4 && (x.startsWith(y) || y.startsWith(x))) return true;
  return shortest >= 5 && distance(x, y) <= 1;
}

function distance(a: string, b: string): number {
  const d = Array.from({ length: a.length + 1 }, (_, i) => [i, ...new Array<number>(b.length).fill(0)]);
  for (let j = 0; j <= b.length; j++) d[0][j] = j;
  for (let i = 1; i <= a.length; i++) {
    for (let j = 1; j <= b.length; j++) {
      d[i][j] = Math.min(d[i - 1][j] + 1, d[i][j - 1] + 1, d[i - 1][j - 1] + (a[i - 1] === b[j - 1] ? 0 : 1));
    }
  }
  return d[a.length][b.length];
}

/** A known buyer the typed name probably means, or null when it is an exact match or looks like someone new. */
export function didYouMean(typed: string, known: string[]): string | null {
  const name = typed.trim();
  if (!name) return null;
  if (known.some((k) => k.trim().toLowerCase() === name.toLowerCase())) return null;
  return known.find((k) => lookAlike(name, k)) ?? null;
}
