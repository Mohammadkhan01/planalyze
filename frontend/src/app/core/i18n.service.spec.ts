import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { plain, setFormatLanguage, taka } from './format';
import { I18n } from './i18n.service';
import { BN } from './translations';

describe('I18n', () => {
  let i18n: I18n;

  beforeEach(() => {
    localStorage.clear();
    i18n = TestBed.inject(I18n);
  });

  afterEach(() => {
    setFormatLanguage('en');
    localStorage.clear();
  });

  it('returns the English text by default', () => {
    expect(i18n.lang()).toBe('en');
    expect(i18n.t('Dashboard')).toBe('Dashboard');
    expect(i18n.t('{n} running', { n: 3 })).toBe('3 running');
  });

  it('switches menu text to Bangla and remembers the choice', () => {
    i18n.set('bn');
    expect(i18n.t('Dashboard')).toBe('ড্যাশবোর্ড');
    expect(i18n.t('Daily operations')).toBe('দৈনিক কার্যক্রম');
    expect(localStorage.getItem('farmops.lang')).toBe('bn');
    expect(document.documentElement.lang).toBe('bn');
  });

  it('falls back to English for text without a translation', () => {
    i18n.set('bn');
    expect(i18n.t('Some brand new label')).toBe('Some brand new label');
  });

  it('fills placeholders and localises numbers in Bangla', () => {
    i18n.set('bn');
    expect(i18n.t('{n} running', { n: 12 })).toBe('১২টি চলমান');
    expect(i18n.t('Close {name}', { name: 'পুকুর ১' })).toBe('পুকুর ১ শেষ করুন');
  });

  it('formats money and numbers with Bangla digits and keeps the taka sign', () => {
    i18n.set('bn');
    expect(plain(1500)).toBe('১,৫০০');
    expect(taka(-500)).toBe('-৳৫০০');
    i18n.set('en');
    expect(taka(-500)).toBe('-৳500');
  });

  it('keeps every placeholder from the English text in its Bangla translation', () => {
    const placeholders = (text: string) => (text.match(/\{\w+\}/g) ?? []).sort().join(',');
    for (const [english, bangla] of Object.entries(BN)) {
      expect(placeholders(bangla), english).toBe(placeholders(english));
    }
  });

  it('translates server messages that arrive with the numbers already filled in', () => {
    i18n.set('bn');
    expect(i18n.t('Only 5 are recorded in this cycle, so 9 cannot leave it.')).toBe('এই চক্রে মাত্র ৫টি লেখা আছে, তাই ৯টি কমানো যাবে না।');
    expect(i18n.t('Only 12.5 kg of Goat feed is in stock.')).toBe('মজুতে Goat feed আছে মাত্র ১২.৫ কেজি।');
    expect(i18n.t('This unit already has an active Cattle cycle. Close it before starting another.')).toContain('গরু');
  });

  it('leaves server messages alone in English', () => {
    expect(i18n.t('Only 5 are recorded in this cycle, so 9 cannot leave it.')).toBe('Only 5 are recorded in this cycle, so 9 cannot leave it.');
  });
});
