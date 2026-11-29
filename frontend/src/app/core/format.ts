export type Lang = 'en' | 'bn';

let lang: Lang = 'en';

const numberFormats: Record<Lang, Intl.NumberFormat> = {
  en: new Intl.NumberFormat('en-IN', { minimumFractionDigits: 0, maximumFractionDigits: 2 }),
  bn: new Intl.NumberFormat('bn-BD', { minimumFractionDigits: 0, maximumFractionDigits: 2 }),
};
const moneyFormats: Record<Lang, Intl.NumberFormat> = {
  en: new Intl.NumberFormat('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 }),
  bn: new Intl.NumberFormat('bn-BD', { minimumFractionDigits: 2, maximumFractionDigits: 2 }),
};
const locales: Record<Lang, string> = { en: 'en-GB', bn: 'bn-BD' };

/** Formatters follow the language chosen in the menu. Set by the I18n service before the view re-renders. */
export function setFormatLanguage(next: Lang): void {
  lang = next;
}

export function taka(value: number | null | undefined): string {
  if (value === null || value === undefined) return '-';
  const abs = Math.abs(value);
  const fixed = Number.isInteger(abs) ? numberFormats[lang] : moneyFormats[lang];
  return `${value < 0 ? '-' : ''}৳${fixed.format(abs)}`;
}

/** Short money label for chart axes, e.g. ৳1.2L or ৳45K. */
export function compact(value: number): string {
  const out = new Intl.NumberFormat(locales[lang], { notation: 'compact', maximumFractionDigits: 1 }).format(Math.abs(value));
  return `${value < 0 ? '-' : ''}৳${out}`;
}

/** Replaces the digits in a text such as a 06:30 time so they follow the chosen language. */
export function digits(text: string): string {
  return text.replace(/\d/g, (d) => numberFormats[lang].format(Number(d)));
}

/** Local clock time of a UTC timestamp, e.g. 6:42 am or ৬:৪২ AM. */
export function timeOfDay(iso: string | null | undefined): string {
  if (!iso) return '-';
  const utc = /[zZ]|[+-]\d\d:\d\d$/.test(iso) ? iso : `${iso}Z`;
  const text = new Intl.DateTimeFormat(locales[lang], { hour: 'numeric', minute: '2-digit' }).format(new Date(utc));
  return lang === 'bn' ? text.replace(/\bAM\b/i, 'পূর্বাহ্ণ').replace(/\bPM\b/i, 'অপরাহ্ণ') : text;
}

export function plain(value: number | null | undefined): string {
  return value === null || value === undefined ? '-' : numberFormats[lang].format(value);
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
  return new Intl.DateTimeFormat(locales[lang], { day: 'numeric', month: 'short', year: 'numeric' }).format(new Date(y, m - 1, d));
}

export function newId(): string {
  return crypto.randomUUID();
}

export function categoryLabel(key: string): string {
  return key.replace(/([a-z])([A-Z])/g, '$1 $2');
}

export function statusLabel(status: string): string {
  switch (status) {
    case 'OnTrack': return 'On track';
    case 'Tight': return 'Tight margin';
    case 'AtRisk': return 'Loss risk';
    default: return 'No forecast';
  }
}

export function statusClass(status: string): string {
  switch (status) {
    case 'OnTrack': return 'good';
    case 'Tight': return 'warn';
    case 'AtRisk': return 'bad';
    default: return '';
  }
}

export function longDate(iso: string): string {
  const [y, m, d] = iso.split('-').map(Number);
  return new Intl.DateTimeFormat(locales[lang], { weekday: 'long', day: 'numeric', month: 'long' }).format(new Date(y, m - 1, d));
}

export function shortDay(iso: string): string {
  const [y, m, d] = iso.split('-').map(Number);
  return new Intl.DateTimeFormat(locales[lang], { day: 'numeric', month: 'short' }).format(new Date(y, m - 1, d));
}
