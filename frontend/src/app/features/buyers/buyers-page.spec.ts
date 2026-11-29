import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { FarmContext } from '../../core/farm-context.service';
import { BuyerBalance } from '../../core/models';
import { BuyersPage } from './buyers-page';

const buyer = (name: string, due: number): BuyerBalance => ({ name, deals: 2, totalSold: 10000, paidAtSale: 4000, paidLater: 0, due, lastDealDate: '2026-11-01' });

function answer(ctrl: HttpTestingController, buyers: BuyerBalance[], duplicates: unknown[]): void {
  ctrl.match((r) => r.url === '/api/v1/buyers').forEach((r) => r.flush(buyers));
  ctrl.match((r) => r.url === '/api/v1/buyers/duplicates').forEach((r) => r.flush(duplicates));
}

async function render(duplicates: { names: string[]; suggested: string }[] = []) {
  localStorage.clear();
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      provideHttpClient(),
      provideHttpClientTesting(),
      { provide: FarmContext, useValue: { selected: signal({ id: 'f1' }), loaded: signal(true), farms: signal([{ id: 'f1' }]) } },
    ],
  });
  const fixture = TestBed.createComponent(BuyersPage);
  const ctrl = TestBed.inject(HttpTestingController);
  await fixture.whenStable();
  answer(ctrl, [buyer('Rahim', 6000), buyer('Rahim Bepary', 2000)], duplicates);
  await fixture.whenStable();
  return { fixture, ctrl, el: fixture.nativeElement as HTMLElement };
}

describe('BuyersPage', () => {
  afterEach(() => vi.restoreAllMocks());

  it('lists each buyer and what they owe', async () => {
    const { el } = await render();
    expect(el.textContent).toContain('Rahim');
    expect(el.textContent).toContain('Rahim Bepary');
  });

  it('shows no duplicate banner when every name is distinct', async () => {
    const { el } = await render();
    expect(el.textContent).not.toContain('These names may be the same buyer');
  });

  it('offers to combine names that look like one buyer, and combines them on confirmation', async () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    const { fixture, ctrl, el } = await render([{ names: ['Rahim', 'Rahim Bepary'], suggested: 'Rahim' }]);
    expect(el.textContent).toContain('These names may be the same buyer');

    [...el.querySelectorAll('button')].find((b) => b.textContent!.includes('Combine into Rahim'))!.click();
    const merge = ctrl.expectOne('/api/v1/buyers/merge');
    expect(merge.request.body).toEqual({ farmId: 'f1', from: 'Rahim Bepary', into: 'Rahim' });
    merge.flush(3);
    await fixture.whenStable();

    answer(ctrl, [buyer('Rahim', 8000)], []);
    await fixture.whenStable();
    expect(el.textContent).toContain('Combined into "Rahim".');
  });

  it('does nothing when the person cancels the combine', async () => {
    vi.spyOn(window, 'confirm').mockReturnValue(false);
    const { ctrl, el } = await render([{ names: ['Rahim', 'Rahim Bepary'], suggested: 'Rahim' }]);
    [...el.querySelectorAll('button')].find((b) => b.textContent!.includes('Combine into Rahim'))!.click();
    ctrl.expectNone('/api/v1/buyers/merge');
  });
});
