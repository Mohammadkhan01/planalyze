import { periodRange } from './cashbook-page';

describe('cash book period', () => {
  const now = new Date(2026, 11, 4);

  it('covers the last 30 days including today', () => {
    expect(periodRange('30', now, { from: '', to: '' })).toEqual({ from: '2026-11-05', to: '2026-12-04' });
  });

  it('starts at the first of the month', () => {
    expect(periodRange('month', now, { from: '', to: '' })).toEqual({ from: '2026-12-01', to: '2026-12-04' });
  });

  it('covers the last 90 days', () => {
    expect(periodRange('90', now, { from: '', to: '' })).toEqual({ from: '2026-09-06', to: '2026-12-04' });
  });

  it('uses the chosen dates', () => {
    expect(periodRange('custom', now, { from: '2026-01-01', to: '2026-01-31' })).toEqual({ from: '2026-01-01', to: '2026-01-31' });
  });
});
