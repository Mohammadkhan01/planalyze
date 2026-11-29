import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import { FarmContext } from '../../core/farm-context.service';
import { RoutineDay } from '../../core/models';
import { RoutinePage } from './routine-page';

const day = (done = false): RoutineDay => ({
  date: '2026-11-10',
  total: 2,
  done: done ? 1 : 0,
  items: [
    { taskId: 't1', title: 'Feed the cattle', start: '06:00', end: '07:00', done, doneBy: null, doneAtUtc: null },
    { taskId: 't2', title: 'Collect eggs', start: '08:00', end: '09:00', done: false, doneBy: null, doneAtUtc: null },
  ],
});

async function render() {
  localStorage.clear();
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      provideHttpClient(),
      provideHttpClientTesting(),
      { provide: FarmContext, useValue: { selected: signal({ id: 'f1' }), loaded: signal(true), farms: signal([{ id: 'f1' }]) } },
    ],
  });
  const fixture = TestBed.createComponent(RoutinePage);
  const ctrl = TestBed.inject(HttpTestingController);
  await fixture.whenStable();
  ctrl.match((r) => r.url === '/api/v1/alerts').forEach((r) => r.flush([]));
  ctrl.expectOne((r) => r.url === '/api/v1/routine/day').flush(day());
  await fixture.whenStable();
  return { fixture, ctrl, el: fixture.nativeElement as HTMLElement };
}

describe('RoutinePage', () => {
  it('lists the day and its progress', async () => {
    const { el } = await render();
    expect(el.textContent).toContain('Feed the cattle');
    expect(el.textContent).toContain('0 of 2 done');
  });

  it('ticks a task from the server answer', async () => {
    const { fixture, ctrl, el } = await render();
    el.querySelector<HTMLButtonElement>('button.task')!.click();
    const put = ctrl.expectOne((r) => r.method === 'PUT' && r.url.includes('/routine/tasks/t1/completions/'));
    expect(put.request.body).toEqual({ done: true });
    put.flush(day(true).items[0]);
    await fixture.whenStable();

    expect(el.querySelector('button.task')!.getAttribute('aria-checked')).toBe('true');
    expect(el.textContent).toContain('1 of 2 done');
  });

  it('shows a tick made without a connection as done and keeps it to send later', async () => {
    const { fixture, ctrl, el } = await render();
    TestBed.inject(AuthService).login('a@b.co', 'password1').subscribe();
    ctrl.expectOne('/api/v1/auth/login').flush({
      accessToken: 'tok',
      expiresAtUtc: new Date(Date.now() + 3_600_000).toISOString(),
      user: { id: 'u1', email: 'a@b.co', displayName: 'Ada', role: 'Worker', tenantId: 't1', tenantName: 'Farm' },
    });
    el.querySelector<HTMLButtonElement>('button.task')!.click();
    ctrl.expectOne((r) => r.method === 'PUT').error(new ProgressEvent('error'), { status: 0, statusText: 'Unknown Error' });
    await fixture.whenStable();

    expect(el.querySelector('button.task')!.getAttribute('aria-checked')).toBe('true');
    expect(el.textContent).toContain('1 of 2 done');
    expect(el.querySelector('[role=alert]')).toBeNull();
  });

  it('shows the reason when the server refuses a tick', async () => {
    const { fixture, ctrl, el } = await render();
    el.querySelector<HTMLButtonElement>('button.task')!.click();
    ctrl.expectOne((r) => r.method === 'PUT').flush({ detail: 'That day has not happened yet.' }, { status: 400, statusText: 'Bad Request' });
    await fixture.whenStable();

    expect(el.querySelector('[role=alert]')!.textContent).toContain('That day has not happened yet.');
    expect(el.querySelector('button.task')!.getAttribute('aria-checked')).toBe('false');
  });
});
