export interface ReceiptFields {
  amount: number | null;
  date: string | null;
  vendor: string | null;
}

const BANGLA_DIGITS = '০১২৩৪৫৬৭৮৯';

export function westernDigits(text: string): string {
  return text.replace(/[০-৯]/g, (d) => String(BANGLA_DIGITS.indexOf(d)));
}

const TOTAL_WORDS = /(grand\s*total|net\s*(payable|amount)|total\s*(amount|payable|due|bill)?|amount\s*(due|payable|paid)|payable|balance\s*due|সর্বমোট|মোট|পরিশোধযোগ্য|সর্বমোট\s*টাকা)/i;
const SKIP_WORDS = /(sub\s*-?\s*total|vat|tax|discount|change|cash\s*given|tendered|phone|mobile|tel|ফোন|মোবাইল|ছাড়)/i;
const MONTHS = ['jan', 'feb', 'mar', 'apr', 'may', 'jun', 'jul', 'aug', 'sep', 'oct', 'nov', 'dec'];
const NOT_A_NAME = /(invoice|receipt|bill\b|cash\s*memo|memo|date|tel|phone|mobile|www\.|http|@|challan|ক্যাশ\s*মেমো|তারিখ|ফোন|মোবাইল|\bno\b|number)/i;

function numbersIn(line: string): number[] {
  const found: number[] = [];
  for (const m of line.matchAll(/(?<![\d.])(\d{1,3}(?:,\d{2,3})+|\d+)(?:\.(\d{1,2}))?(?![\d])/g)) {
    const whole = m[1].replace(/,/g, '');
    if (whole.length >= 9) continue;
    const value = Number(m[2] ? `${whole}.${m[2]}` : whole);
    if (Number.isFinite(value) && value > 0) found.push(value);
  }
  return found;
}

export function findAmount(lines: string[]): number | null {
  const totals: number[] = [];
  for (let i = 0; i < lines.length; i++) {
    const line = lines[i];
    if (!TOTAL_WORDS.test(line) || SKIP_WORDS.test(line)) continue;
    const here = numbersIn(line.replace(/\d{1,2}[/.-]\d{1,2}[/.-]\d{2,4}/g, ' '));
    const picked = here.length ? here[here.length - 1] : numbersIn(lines[i + 1] ?? '')[0];
    if (picked) totals.push(picked);
  }
  if (totals.length) return totals[totals.length - 1];

  const all = lines
    .filter((l) => !SKIP_WORDS.test(l))
    .flatMap((l) => numbersIn(l.replace(/\d{1,2}[/.-]\d{1,2}[/.-]\d{2,4}/g, ' ')))
    .filter((n) => n < 10_000_000);
  return all.length ? Math.max(...all) : null;
}

function iso(y: number, m: number, d: number, today: string): string | null {
  const year = y < 100 ? 2000 + y : y;
  const date = new Date(Date.UTC(year, m - 1, d));
  if (date.getUTCFullYear() !== year || date.getUTCMonth() !== m - 1 || date.getUTCDate() !== d) return null;
  const text = date.toISOString().slice(0, 10);
  return text > today || year < 2000 ? null : text;
}

export function findDate(text: string, today: string): string | null {
  const numeric = /(?<!\d)(\d{1,2})\s*[/.\-]\s*(\d{1,2})\s*[/.\-]\s*(\d{4}|\d{2})(?!\d)/.exec(text);
  if (numeric) {
    const found = iso(Number(numeric[3]), Number(numeric[2]), Number(numeric[1]), today);
    if (found) return found;
  }
  const yearFirst = /(?<!\d)(\d{4})\s*[/.\-]\s*(\d{1,2})\s*[/.\-]\s*(\d{1,2})(?!\d)/.exec(text);
  if (yearFirst) {
    const found = iso(Number(yearFirst[1]), Number(yearFirst[2]), Number(yearFirst[3]), today);
    if (found) return found;
  }
  const dayMonth = /(?<!\d)(\d{1,2})(?:st|nd|rd|th)?\s+([A-Za-z]{3,9})\.?,?\s+(\d{4}|\d{2})(?!\d)/.exec(text);
  if (dayMonth) {
    const month = MONTHS.indexOf(dayMonth[2].slice(0, 3).toLowerCase()) + 1;
    if (month > 0) {
      const found = iso(Number(dayMonth[3]), month, Number(dayMonth[1]), today);
      if (found) return found;
    }
  }
  const monthDay = /([A-Za-z]{3,9})\.?\s+(\d{1,2})(?:st|nd|rd|th)?,?\s+(\d{4})(?!\d)/.exec(text);
  if (monthDay) {
    const month = MONTHS.indexOf(monthDay[1].slice(0, 3).toLowerCase()) + 1;
    if (month > 0) return iso(Number(monthDay[3]), month, Number(monthDay[2]), today);
  }
  return null;
}

export function findVendor(lines: string[]): string | null {
  for (const raw of lines.slice(0, 6)) {
    const line = raw.replace(/[^\p{L}\p{M}\p{N}&.,'\- ]/gu, ' ').replace(/\s+/g, ' ').trim();
    const letters = (line.match(/\p{L}/gu) ?? []).length;
    if (letters < 3 || letters < line.length / 2 || NOT_A_NAME.test(line)) continue;
    return line.slice(0, 60);
  }
  return null;
}

/** Best-effort reading of what OCR found on a shop bill. Every field can be null, and the user always reviews them. */
export function parseReceipt(rawText: string, today: string): ReceiptFields {
  const text = westernDigits(rawText);
  const lines = text.split(/\r?\n/).map((l) => l.trim()).filter(Boolean);
  return { amount: findAmount(lines), date: findDate(text, today), vendor: findVendor(lines) };
}
