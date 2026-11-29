import { Injectable, signal } from '@angular/core';
import { Lang, digits, plain, setFormatLanguage } from './format';
import { BN } from './translations';

const LANG_KEY = 'farmops.lang';

export const LANGUAGES: readonly { code: Lang; label: string; short: string }[] = [
  { code: 'en', label: 'English', short: 'EN' },
  { code: 'bn', label: 'বাংলা', short: 'বাং' },
];

/**
 * Light translation layer. English text is the key, so templates stay readable and anything not yet translated
 * simply shows in English. `{name}` placeholders are filled from params; numbers follow the chosen language.
 */
@Injectable({ providedIn: 'root' })
export class I18n {
  readonly lang = signal<Lang>(this.restore());

  constructor() {
    this.apply(this.lang());
  }

  set(next: Lang): void {
    this.apply(next);
    this.lang.set(next);
    try {
      localStorage.setItem(LANG_KEY, next);
    } catch {
      /* storage can be unavailable in private mode; the choice then lasts for the session */
    }
  }

  t(key: string, params?: Record<string, string | number | null | undefined>): string {
    if (this.lang() === 'bn' && !(key in BN)) {
      const viaPattern = translateWithNumbers(key);
      if (viaPattern) return viaPattern;
    }
    const template = this.lang() === 'bn' ? (BN[key] ?? key) : key;
    if (!params) return template;
    return template.replace(/\{(\w+)\}/g, (match, name: string) => {
      const value = params[name];
      if (value === undefined || value === null) return match;
      return typeof value === 'number' ? plain(value) : value;
    });
  }

  private apply(lang: Lang): void {
    setFormatLanguage(lang);
    document.documentElement.lang = lang;
  }

  private restore(): Lang {
    try {
      return localStorage.getItem(LANG_KEY) === 'bn' ? 'bn' : 'en';
    } catch {
      return 'en';
    }
  }
}

interface Pattern {
  regex: RegExp;
  names: string[];
  template: string;
}

let patterns: Pattern[] | null = null;

function buildPatterns(): Pattern[] {
  return Object.entries(BN)
    .filter(([english]) => /\{\w+\}/.test(english))
    .map(([english, template]) => {
      const names: string[] = [];
      const source = english
        .split(/(\{\w+\})/)
        .map((part) => {
          const m = /^\{(\w+)\}$/.exec(part);
          if (!m) return part.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
          names.push(m[1]);
          return '(.+?)';
        })
        .join('');
      return { regex: new RegExp(`^${source}$`), names, template };
    });
}

/**
 * The server words some messages with numbers already filled in ("Only 5 are recorded..."). Those cannot be looked up by
 * their exact text, so they are matched against the translated templates and the numbers are put back in.
 */
function translateWithNumbers(text: string): string | null {
  patterns ??= buildPatterns();
  for (const p of patterns) {
    const match = p.regex.exec(text);
    if (!match) continue;
    const values = Object.fromEntries(p.names.map((name, i) => [name, localise(match[i + 1])]));
    return p.template.replace(/\{(\w+)\}/g, (whole, name: string) => values[name] ?? whole);
  }
  return null;
}

function localise(value: string): string {
  if (/^[\d.,]+$/.test(value)) return digits(value);
  return value in BN ? BN[value] : value;
}
