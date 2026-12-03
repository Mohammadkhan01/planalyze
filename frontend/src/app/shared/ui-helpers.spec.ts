import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { FarmContext } from '../core/farm-context.service';
import { GettingStarted } from './getting-started';
import { HelpTip } from './help-tip';
import { QuickActions } from './quick-actions';

describe('HelpTip', () => {
  it('shows its explanation on tap and hides it on Escape or a tap elsewhere', async () => {
    TestBed.configureTestingModule({});
    const fixture = TestBed.createComponent(HelpTip);
    fixture.componentRef.setInput('text', 'Plain words.');
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    expect(el.querySelector('.tip')).toBeNull();
    el.querySelector('button')!.click();
    await fixture.whenStable();
    expect(el.querySelector('.tip')!.textContent).toContain('Plain words.');
    expect(el.querySelector('button')!.getAttribute('aria-expanded')).toBe('true');

    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    await fixture.whenStable();
    expect(el.querySelector('.tip')).toBeNull();

    el.querySelector('button')!.click();
    await fixture.whenStable();
    document.body.click();
    await fixture.whenStable();
    expect(el.querySelector('.tip')).toBeNull();
  });
});

describe('QuickActions', () => {
  function render(canSeeFinance: boolean, exclude: string[] = []) {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: AuthService, useValue: { canSeeFinance: () => canSeeFinance } }],
    });
    const fixture = TestBed.createComponent(QuickActions);
    fixture.componentRef.setInput('exclude', exclude);
    return fixture;
  }

  it('offers money shortcuts to owners and managers', async () => {
    const fixture = render(true);
    await fixture.whenStable();
    const links = [...(fixture.nativeElement as HTMLElement).querySelectorAll('a')].map((a) => a.getAttribute('href'));
    expect(links).toEqual(expect.arrayContaining(['/routine', '/collect', '/livestock', '/stock', '/expenses', '/wages']));
  });

  it('keeps money shortcuts away from workers and can leave out the page you are on', async () => {
    const fixture = render(false, ['/routine']);
    await fixture.whenStable();
    const links = [...(fixture.nativeElement as HTMLElement).querySelectorAll('a')].map((a) => a.getAttribute('href'));
    expect(links).not.toContain('/expenses');
    expect(links).not.toContain('/wages');
    expect(links).not.toContain('/routine');
    expect(links).toContain('/collect');
  });
});

describe('GettingStarted', () => {
  async function render(units: unknown[], tasks: unknown[], items: unknown[], cycles: unknown[]) {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: FarmContext, useValue: { selected: signal({ id: 'f1' }), cycles: signal(cycles) } },
      ],
    });
    const fixture = TestBed.createComponent(GettingStarted);
    const ctrl = TestBed.inject(HttpTestingController);
    await fixture.whenStable();
    ctrl.expectOne((r) => r.url === '/api/v1/units').flush(units);
    ctrl.expectOne((r) => r.url === '/api/v1/routine/tasks').flush(tasks);
    ctrl.expectOne((r) => r.url === '/api/v1/stock/items').flush(items);
    await fixture.whenStable();
    return fixture.nativeElement as HTMLElement;
  }

  it('lists what is still to do and ticks what is done', async () => {
    const el = await render([{ id: 'u1' }], [], [], []);
    expect(el.textContent).toContain('Get your farm ready');
    expect(el.textContent).toContain('1 of 4 done');
    expect(el.querySelectorAll('li.done')).toHaveLength(1);
    expect(el.querySelectorAll('li a')).toHaveLength(3);
  });

  it('disappears once everything is set up', async () => {
    const el = await render([{ id: 'u1' }], [{ id: 't1' }], [{ id: 's1' }], [{ id: 'c1' }]);
    expect(el.querySelector('section')).toBeNull();
  });

  it('can be hidden and stays hidden', async () => {
    const el = await render([], [], [], []);
    el.querySelector<HTMLButtonElement>('button')!.click();
    expect(localStorage.getItem('farmops.gettingStarted.hidden')).toBe('1');
  });
});
