import { Injectable, signal } from '@angular/core';
import { Lang, plain, setFormatLanguage } from './format';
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
