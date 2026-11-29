import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { AuthService } from './auth.service';
import { FarmApi } from './farm-api.service';
import { Farm } from './models';

const FARM_KEY = 'farmops.farm';

/** Holds the farm the user is currently looking at, shared by every page. */
@Injectable({ providedIn: 'root' })
export class FarmContext {
  private readonly api = inject(FarmApi);
  private readonly auth = inject(AuthService);

  readonly farms = signal<Farm[]>([]);
  readonly loaded = signal(false);
  readonly selectedId = signal<string | null>(localStorage.getItem(FARM_KEY));

  readonly selected = computed(() => {
    const list = this.farms();
    return list.find((f) => f.id === this.selectedId()) ?? list[0] ?? null;
  });

  constructor() {
    effect(() => {
      if (this.auth.isAuthenticated()) this.reload();
      else {
        this.farms.set([]);
        this.loaded.set(false);
      }
    });
  }

  reload(): void {
    this.api.farms().subscribe({
      next: (farms) => {
        this.farms.set(farms);
        this.loaded.set(true);
      },
      error: () => this.loaded.set(true),
    });
  }

  select(id: string): void {
    this.selectedId.set(id);
    localStorage.setItem(FARM_KEY, id);
  }
}
