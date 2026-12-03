import { signal } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { FarmContext } from '../core/farm-context.service';
import { I18n } from '../core/i18n.service';
import { Alert } from '../core/models';
import { AlertsPanel } from './alerts-panel';

const alerts: Alert[] = [
  { kind: 'stock-low', severity: 'warning', subject: 'Broiler feed', detail: 'kg', amount: 40, days: null, link: '/stock' },
  { kind: 'buyer-due', severity: 'critical', subject: 'Rahim', detail: null, amount: 12000, days: 31, link: '/buyers' },
];

describe('AlertsPanel', () => {
  async function render() {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: FarmContext, useValue: { selected: signal({ id: 'f1', name: 'Home farm' }) } },
      ],
    });
    const fixture = TestBed.createComponent(AlertsPanel);
    await fixture.whenStable();
    return { fixture, ctrl: TestBed.inject(HttpTestingController), el: fixture.nativeElement as HTMLElement };
  }

  it('shows nothing when there is nothing to say', async () => {
    const { fixture, ctrl, el } = await render();
    ctrl.expectOne((r) => r.url === '/api/v1/alerts').flush([]);
    await fixture.whenStable();
    expect(el.querySelector('section')).toBeNull();
  });

  it('words each alert and marks the critical one', async () => {
    const { fixture, ctrl, el } = await render();
    ctrl.expectOne((r) => r.url === '/api/v1/alerts' && r.params.get('farmId') === 'f1').flush(alerts);
    await fixture.whenStable();

    const rows = [...el.querySelectorAll('li')];
    expect(rows).toHaveLength(2);
    expect(rows[0].textContent).toContain('Broiler feed is running low');
    expect(rows[1].classList).toContain('critical');
    expect(rows[1].querySelector('a')!.getAttribute('href')).toBe('/buyers');
  });

  it('words the supplier, calving and weighing alerts', async () => {
    const { fixture, ctrl, el } = await render();
    ctrl.expectOne((r) => r.url === '/api/v1/alerts').flush([
      { kind: 'supplier-due', severity: 'warning', subject: 'Feed Mill', detail: null, amount: 5000, days: 35, link: '/suppliers' },
      { kind: 'calving-soon', severity: 'critical', subject: 'C-12 (Lali)', detail: null, amount: null, days: 2, link: '/animals/x' },
      { kind: 'calving-soon', severity: 'warning', subject: 'C-13', detail: null, amount: null, days: -3, link: '/animals/y' },
      { kind: 'weigh-due', severity: 'warning', subject: null, detail: null, amount: 4, days: null, link: '/animals' },
    ] satisfies Alert[]);
    await fixture.whenStable();
    const text = [...el.querySelectorAll('li')].map((li) => li.textContent ?? '');
    expect(text[0]).toContain('You owe Feed Mill');
    expect(text[1]).toContain('C-12 (Lali) is expected to calve in 2 days');
    expect(text[2]).toContain('C-13 is 3 days past its expected calving date');
    expect(text[3]).toContain('4 animals have not been weighed');
  });

  it('words the alerts in Bangla with Bangla digits', async () => {
    const { fixture, ctrl, el } = await render();
    TestBed.inject(I18n).set('bn');
    ctrl.expectOne((r) => r.url === '/api/v1/alerts').flush(alerts);
    await fixture.whenStable();
    expect(el.textContent).toContain('৩১');
    expect(el.textContent).not.toContain('is running low');
  });

  it('shows nothing when the alerts cannot be loaded', async () => {
    const { fixture, ctrl, el } = await render();
    ctrl.expectOne((r) => r.url === '/api/v1/alerts').flush({}, { status: 500, statusText: 'Error' });
    await fixture.whenStable();
    expect(el.querySelector('section')).toBeNull();
  });
});
