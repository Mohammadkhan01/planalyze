import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';
import { FarmApi } from './farm-api.service';
import { AuthResponse, isQueued } from './models';
import { OfflineQueue } from './offline-queue.service';

const session = (id = 'u1'): AuthResponse => ({
  accessToken: 'tok',
  expiresAtUtc: new Date(Date.now() + 3_600_000).toISOString(),
  user: { id, email: 'a@b.co', displayName: 'Ada', role: 'Owner', tenantId: 't1', tenantName: 'Farm' },
});

function setup(userId = 'u1') {
  TestBed.configureTestingModule({
    providers: [provideRouter([]), provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting()],
  });
  const auth = TestBed.inject(AuthService);
  const ctrl = TestBed.inject(HttpTestingController);
  auth.login('a@b.co', 'password1').subscribe();
  ctrl.expectOne('/api/v1/auth/login').flush(session(userId));
  return { auth, ctrl, api: TestBed.inject(FarmApi), queue: TestBed.inject(OfflineQueue) };
}

const down = { status: 0, statusText: 'Unknown Error' };
const stockEntry = { id: 'm1', itemId: 's1', kind: 'Use' as const, quantity: 2, date: '2026-11-10', totalCost: null, cycleId: null, note: null, supplier: null, recordAsExpense: false };

describe('OfflineQueue', () => {
  beforeEach(() => localStorage.clear());

  it('keeps a request that failed for lack of a connection and tells the caller it was queued', async () => {
    const { api, ctrl, queue } = setup();
    let result: unknown;
    api.recordStock(stockEntry).subscribe((r) => (result = r));
    ctrl.expectOne('/api/v1/stock/movements').error(new ProgressEvent('error'), down);

    expect(isQueued(result)).toBe(true);
    expect(queue.pending()).toBe(1);
    expect(JSON.parse(localStorage.getItem('farmops.queue')!)).toHaveLength(1);
  });

  it('does not queue a request the server turned down', () => {
    const { api, ctrl, queue } = setup();
    let failed = false;
    api.recordStock(stockEntry).subscribe({ error: () => (failed = true) });
    ctrl.expectOne('/api/v1/stock/movements').flush({ detail: 'No.' }, { status: 400, statusText: 'Bad Request' });
    expect(failed).toBe(true);
    expect(queue.pending()).toBe(0);
  });

  it('queues the same entry once, however many times it is retried', () => {
    const { api, ctrl, queue } = setup();
    for (let i = 0; i < 3; i++) {
      api.recordStock(stockEntry).subscribe();
      ctrl.expectOne('/api/v1/stock/movements').error(new ProgressEvent('error'), down);
    }
    expect(queue.pending()).toBe(1);
  });

  it('sends what was kept when the connection is back, and drops it once accepted', async () => {
    const { api, ctrl, queue } = setup();
    api.recordStock(stockEntry).subscribe();
    ctrl.expectOne('/api/v1/stock/movements').error(new ProgressEvent('error'), down);
    TestBed.tick();

    const retry = ctrl.expectOne('/api/v1/stock/movements');
    expect(retry.request.body).toMatchObject({ id: 'm1' });
    retry.flush({});
    expect(queue.pending()).toBe(0);
    expect(queue.sentCount()).toBe(1);
    expect(queue.rejected()).toHaveLength(0);
  });

  it('moves an entry the server refuses to the rejected list instead of retrying forever', () => {
    const { api, ctrl, queue } = setup();
    api.recordStock(stockEntry).subscribe();
    ctrl.expectOne('/api/v1/stock/movements').error(new ProgressEvent('error'), down);
    TestBed.tick();

    ctrl.expectOne('/api/v1/stock/movements').flush({ detail: 'Only 1 kg is in stock.' }, { status: 409, statusText: 'Conflict' });
    expect(queue.pending()).toBe(0);
    expect(queue.rejected()[0].reason).toBe('Only 1 kg is in stock.');
    queue.dismissRejected();
    expect(queue.rejected()).toHaveLength(0);
  });

  it('keeps an entry for a later attempt when the server is down', () => {
    const { api, ctrl, queue } = setup();
    api.recordStock(stockEntry).subscribe();
    ctrl.expectOne('/api/v1/stock/movements').error(new ProgressEvent('error'), down);
    TestBed.tick();

    ctrl.expectOne('/api/v1/stock/movements').flush({}, { status: 503, statusText: 'Unavailable' });
    expect(queue.pending()).toBe(1);
    expect(queue.rejected()).toHaveLength(0);
  });

  it('replaces an earlier attendance mark for the same worker and day', () => {
    const { api, ctrl, queue } = setup();
    api.setAttendance('e1', '2026-11-10', 'Present').subscribe();
    ctrl.expectOne('/api/v1/wages/attendance').error(new ProgressEvent('error'), down);
    api.setAttendance('e1', '2026-11-10', 'Absent').subscribe();
    ctrl.expectOne('/api/v1/wages/attendance').error(new ProgressEvent('error'), down);

    expect(queue.pending()).toBe(1);
    expect(JSON.parse(localStorage.getItem('farmops.queue')!)[0].body.status).toBe('Absent');
  });

  it('only sends entries to the person who made them', () => {
    localStorage.setItem(
      'farmops.queue',
      JSON.stringify([{ key: 'k', method: 'POST', url: '/api/v1/stock/movements', body: { id: 'x' }, label: 'Stock', userId: 'someone-else', at: '2026-11-10T00:00:00Z' }]),
    );
    const { ctrl, queue } = setup('u1');
    TestBed.tick();
    expect(queue.pending()).toBe(0);
    ctrl.expectNone('/api/v1/stock/movements');
  });
});
