import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { DestroyRef, Injectable, computed, effect, inject, signal, untracked } from '@angular/core';
import { Observable, catchError, map, of, throwError } from 'rxjs';
import { AuthService } from './auth.service';
import { Queued } from './models';

export interface QueuedRequest {
  key: string;
  method: 'POST' | 'PUT';
  url: string;
  body: unknown;
  label: string;
  userId: string;
  at: string;
}

export interface RejectedRequest {
  label: string;
  reason: string;
  at: string;
}

const QUEUE_KEY = 'farmops.queue';
const REJECTED_KEY = 'farmops.queue.rejected';
const RETRY_MS = 30_000;

function read<T>(key: string): T[] {
  try {
    const parsed: unknown = JSON.parse(localStorage.getItem(key) ?? '[]');
    return Array.isArray(parsed) ? (parsed as T[]) : [];
  } catch {
    return [];
  }
}

function write(key: string, value: unknown[]): void {
  try {
    localStorage.setItem(key, JSON.stringify(value));
  } catch {
    // Storage full or blocked: the entry simply is not kept, and the caller already told the user.
  }
}

/**
 * Keeps entries made without a connection on the phone and sends them when it is back. Only requests that are safe to
 * repeat are queued: each carries a client-made id (or is a PUT that sets a state), so a retry can never double count.
 * Entries belong to the person who made them, and are only sent when that person is signed in.
 */
@Injectable({ providedIn: 'root' })
export class OfflineQueue {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);

  readonly online = signal(typeof navigator === 'undefined' ? true : navigator.onLine);
  private readonly all = signal<QueuedRequest[]>(read<QueuedRequest>(QUEUE_KEY));
  readonly rejected = signal<RejectedRequest[]>(read<RejectedRequest>(REJECTED_KEY));
  readonly mine = computed(() => this.all().filter((q) => q.userId === this.auth.user()?.id));
  readonly pending = computed(() => this.mine().length);
  readonly sending = signal(false);
  /** Bumped after each successful send so pages can reload what they show. */
  readonly sentCount = signal(0);

  constructor() {
    const onOnline = () => {
      this.online.set(true);
      this.auth.finishPendingLogout();
      if (this.auth.offlineSession()) this.auth.refresh().subscribe(() => this.flush());
      else this.flush();
    };
    const onOffline = () => this.online.set(false);
    window.addEventListener('online', onOnline);
    window.addEventListener('offline', onOffline);
    const timer = setInterval(() => this.pending() > 0 && this.flush(), RETRY_MS);
    inject(DestroyRef).onDestroy(() => {
      window.removeEventListener('online', onOnline);
      window.removeEventListener('offline', onOffline);
      clearInterval(timer);
    });
    effect(() => {
      if (this.pending() > 0) untracked(() => this.flush());
    });
  }

  /** Sends the request now, or keeps it for later when there is no connection. */
  send<T>(method: 'POST' | 'PUT', url: string, body: unknown, label: string): Observable<T | Queued> {
    const request$ = method === 'POST' ? this.http.post<T>(url, body) : this.http.put<T>(url, body);
    return request$.pipe(
      catchError((error: unknown) => {
        if (!(error instanceof HttpErrorResponse) || error.status !== 0) return throwError(() => error);
        const userId = this.auth.user()?.id;
        if (!userId) return throwError(() => error);
        this.enqueue({ key: keyOf(method, url, body), method, url, body, label, userId, at: new Date().toISOString() });
        return of({ queued: true } as Queued);
      }),
    );
  }

  dismissRejected(): void {
    this.rejected.set([]);
    write(REJECTED_KEY, []);
  }

  flush(): void {
    if (this.sending() || !this.online()) return;
    const next = this.mine()[0];
    if (!next) return;

    this.sending.set(true);
    const call = next.method === 'POST' ? this.http.post(next.url, next.body) : this.http.put(next.url, next.body);
    call.pipe(map(() => 'sent' as const), catchError((e: unknown) => of(classify(e)))).subscribe((outcome) => {
      this.sending.set(false);
      if (outcome === 'retry') return;
      this.remove(next.key);
      if (outcome === 'sent') this.sentCount.update((n) => n + 1);
      else this.reject(next, outcome.reason);
      this.flush();
    });
  }

  private enqueue(item: QueuedRequest): void {
    const rest = this.all().filter((q) => q.key !== item.key);
    this.all.set([...rest, item]);
    write(QUEUE_KEY, this.all());
  }

  private remove(key: string): void {
    this.all.set(this.all().filter((q) => q.key !== key));
    write(QUEUE_KEY, this.all());
  }

  private reject(item: QueuedRequest, reason: string): void {
    this.rejected.set([...this.rejected(), { label: item.label, reason, at: item.at }]);
    write(REJECTED_KEY, this.rejected());
  }
}

function keyOf(method: string, url: string, body: unknown): string {
  const b = (typeof body === 'object' && body !== null ? body : {}) as { id?: unknown; employeeId?: unknown; date?: unknown };
  if (typeof b.id === 'string') return `${method} ${url} #${b.id}`;
  if (typeof b.employeeId === 'string') return `${method} ${url} ${b.employeeId} ${String(b.date)}`;
  return `${method} ${url}`;
}

function classify(error: unknown): 'retry' | { reason: string } {
  if (!(error instanceof HttpErrorResponse)) return 'retry';
  if (error.status === 0 || error.status >= 500 || error.status === 401 || error.status === 408 || error.status === 429) return 'retry';
  const problem = error.error as { detail?: string; title?: string; errors?: Record<string, string[]> } | null;
  const first = problem?.errors ? Object.values(problem.errors).flat()[0] : undefined;
  return { reason: first ?? problem?.detail ?? problem?.title ?? `Rejected (${error.status})` };
}
