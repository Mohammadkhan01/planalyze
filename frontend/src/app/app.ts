import { Component, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { AuthService } from './core/auth.service';
import { ENTERPRISE_GROUPS } from './core/enterprises';
import { FarmContext } from './core/farm-context.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App {
  protected readonly auth = inject(AuthService);
  protected readonly farm = inject(FarmContext);
  private readonly router = inject(Router);

  protected readonly groups = ENTERPRISE_GROUPS;
  protected readonly navOpen = signal(false);
  protected readonly activitiesOpen = signal(true);

  constructor() {
    this.router.events
      .pipe(filter((e) => e instanceof NavigationEnd), map(() => false))
      .subscribe(() => this.navOpen.set(false));
  }

  protected pick(event: Event): void {
    this.farm.select((event.target as HTMLSelectElement).value);
  }
}
