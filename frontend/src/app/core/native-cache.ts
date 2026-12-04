import { HttpEvent, HttpResponse } from '@angular/common/http';
import { Observable, catchError, of, tap, throwError } from 'rxjs';

const PREFIX = 'farmops.cache:';
const MAX_ENTRIES = 120;
const MAX_AGE_MS = 7 * 24 * 60 * 60 * 1000;

interface Entry {
  at: number;
  body: unknown;
}

/**
 * A browser keeps the last answers for offline reading in its service worker. The app has no service worker, so the same
 * job is done here: the last good answer to each read is kept on the phone and shown when the server cannot be reached.
 */
export function withOfflineCopy<T>(key: string, call: Observable<HttpEvent<T>>): Observable<HttpEvent<T>> {
  return call.pipe(
    tap((event) => {
      if (event instanceof HttpResponse && event.ok) store(key, event.body);
    }),
    catchError((error: unknown) => {
      const offline = typeof error === 'object' && error !== null && (error as { status?: number }).status === 0;
      const copy = offline ? read(key) : undefined;
      return copy === undefined ? throwError(() => error) : of(new HttpResponse<T>({ body: copy as T, status: 200 }));
    }),
  );
}

export function clearOfflineCopies(): void {
  try {
    for (const key of keys()) localStorage.removeItem(key);
  } catch {
    /* storage can be unavailable */
  }
}

function keys(): string[] {
  const found: string[] = [];
  for (let i = 0; i < localStorage.length; i++) {
    const key = localStorage.key(i);
    if (key?.startsWith(PREFIX)) found.push(key);
  }
  return found;
}

function store(key: string, body: unknown): void {
  try {
    localStorage.setItem(PREFIX + key, JSON.stringify({ at: Date.now(), body } satisfies Entry));
    const all = keys();
    if (all.length > MAX_ENTRIES) {
      const dated = all.map((k) => ({ k, at: (JSON.parse(localStorage.getItem(k) ?? '{}') as Partial<Entry>).at ?? 0 })).sort((a, b) => a.at - b.at);
      for (const { k } of dated.slice(0, all.length - MAX_ENTRIES)) localStorage.removeItem(k);
    }
  } catch {
    /* storage is full or unavailable: reading offline just will not have this one */
  }
}

function read(key: string): unknown {
  try {
    const entry = JSON.parse(localStorage.getItem(PREFIX + key) ?? 'null') as Entry | null;
    return entry && Date.now() - entry.at < MAX_AGE_MS ? entry.body : undefined;
  } catch {
    return undefined;
  }
}
