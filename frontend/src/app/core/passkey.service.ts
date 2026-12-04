import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom, map } from 'rxjs';
import { AuthResponse } from './models';
import { createPasskey, deviceLabel, getPasskey } from './passkey';

export interface PasskeyDevice {
  id: string;
  label: string;
  createdAtUtc: string;
  lastUsedAtUtc: string | null;
}

interface Challenge<T> {
  challengeId: string;
  options: T;
}

const BASE = '/api/v1/auth/passkeys';

/** Face and fingerprint sign-in: the server's side of the conversation, around what the phone does. */
@Injectable({ providedIn: 'root' })
export class PasskeyService {
  private readonly http = inject(HttpClient);

  enabled(): Observable<boolean> {
    return this.http.get<{ enabled: boolean }>(`${BASE}/status`).pipe(map((s) => s.enabled));
  }

  list(): Observable<PasskeyDevice[]> {
    return this.http.get<PasskeyDevice[]>(BASE);
  }

  remove(id: string): Observable<void> {
    return this.http.delete<void>(`${BASE}/${id}`);
  }

  /** Sets up the phone the person is holding. Resolves to null when they close the phone's prompt. */
  async register(): Promise<PasskeyDevice | null> {
    const challenge = await firstValueFrom(this.http.post<Challenge<Parameters<typeof createPasskey>[0]>>(`${BASE}/register/options`, {}));
    const response = await createPasskey(challenge.options);
    if (!response) return null;
    return firstValueFrom(this.http.post<PasskeyDevice>(`${BASE}/register`, { challengeId: challenge.challengeId, response, label: deviceLabel() }));
  }

  /** Asks the phone to prove who is holding it. Resolves to null when they close the phone's prompt. */
  async signIn(): Promise<AuthResponse | null> {
    const challenge = await firstValueFrom(this.http.post<Challenge<Parameters<typeof getPasskey>[0]>>(`${BASE}/login/options`, {}));
    const response = await getPasskey(challenge.options);
    if (!response) return null;
    return firstValueFrom(this.http.post<AuthResponse>(`${BASE}/login`, { challengeId: challenge.challengeId, response }));
  }
}
