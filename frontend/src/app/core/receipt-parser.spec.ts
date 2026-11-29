import { describe, expect, it } from 'vitest';
import { findDate, parseReceipt, westernDigits } from './receipt-parser';

const TODAY = '2026-11-29';

describe('receipt parser', () => {
  it('reads total, date and shop name from an English bill', () => {
    const text = `Mamun Feed Store
Bhaluka, Mymensingh
Cash Memo No 4471
Date: 12/11/2026
Broiler starter 20 bag   42,000.00
Subtotal              42,000.00
Discount                 500.00
Grand Total           41,500.00
Cash given            50,000.00`;
    expect(parseReceipt(text, TODAY)).toEqual({ amount: 41500, date: '2026-11-12', vendor: 'Mamun Feed Store' });
  });

  it('reads Bangla digits and the Bangla word for total', () => {
    const text = `রহিম ফিড হাউস
তারিখ: ০৫/১১/২০২৬
গরুর খাবার ৫ বস্তা ৯,০০০
মোট ৯,০০০`;
    const found = parseReceipt(text, TODAY);
    expect(found.amount).toBe(9000);
    expect(found.date).toBe('2026-11-05');
    expect(found.vendor).toBe('রহিম ফিড হাউস');
  });

  it('falls back to the largest sensible number when there is no total line', () => {
    expect(parseReceipt('Hasan Traders\nPump 22000\nDelivery 300', TODAY).amount).toBe(22000);
  });

  it('ignores phone numbers when guessing an amount', () => {
    expect(parseReceipt('Shop\nPhone 01711000000\nTotal 350', TODAY).amount).toBe(350);
  });

  it('returns nothing it cannot find', () => {
    expect(parseReceipt('', TODAY)).toEqual({ amount: null, date: null, vendor: null });
  });

  it.each([
    ['5 Nov 2026', '2026-11-05'],
    ['Nov 5, 2026', '2026-11-05'],
    ['2026-11-05', '2026-11-05'],
    ['05.11.26', '2026-11-05'],
    ['31/02/2026', null],
    ['01/01/2030', null],
  ])('date %s', (text, expected) => expect(findDate(text, TODAY)).toBe(expected));

  it('converts Bangla digits', () => expect(westernDigits('১২৩৪৫৬৭৮৯০')).toBe('1234567890'));
});
