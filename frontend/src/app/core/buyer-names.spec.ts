import { describe, expect, it } from 'vitest';
import { didYouMean, lookAlike } from './buyer-names';

describe('buyer names', () => {
  it.each([
    ['Rahim', 'rahim', true],
    ['Rahim', 'Rahim Bepary', true],
    ['Rahim Vai', 'Rahim', true],
    ['Karimullah', 'Karimulah', true],
    ['Karim', 'Salam', false],
    ['Rahim', 'Rahman', false],
    ['Ali', 'Alim', false],
  ])('%s vs %s -> %s', (a, b, expected) => expect(lookAlike(a, b)).toBe(expected));

  it('suggests a known buyer for a near miss', () => {
    expect(didYouMean('rahim', ['Rahim Bepary', 'Salam'])).toBe('Rahim Bepary');
  });

  it('stays quiet for an exact match, an empty name or a new buyer', () => {
    expect(didYouMean('Salam', ['Rahim Bepary', 'Salam'])).toBeNull();
    expect(didYouMean('  ', ['Salam'])).toBeNull();
    expect(didYouMean('Jamal', ['Rahim Bepary', 'Salam'])).toBeNull();
  });
});
