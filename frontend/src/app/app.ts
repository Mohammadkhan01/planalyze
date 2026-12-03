import { Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { AuthService } from './core/auth.service';
import { ENTERPRISE_GROUPS } from './core/enterprises';
import { FarmContext } from './core/farm-context.service';
import { plain } from './core/format';
import { I18n, LANGUAGES } from './core/i18n.service';
import { LanguageSwitch } from './core/language-switch';
import { TPipe } from './core/t.pipe';
import { Icon } from './shared/icon';
import { SyncBanner } from './shared/sync-banner';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, TPipe, LanguageSwitch, SyncBanner, Icon],
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App {
  protected readonly auth = inject(AuthService);
  protected readonly farm = inject(FarmContext);
  protected readonly i18n = inject(I18n);
  protected readonly languages = LANGUAGES;
  protected readonly plain = plain;
  private readonly router = inject(Router);

  protected readonly groups = ENTERPRISE_GROUPS;
  protected readonly navOpen = signal(false);
  protected readonly activitiesOpen = signal(this.router.url.startsWith('/activity'));
  private readonly url = signal(this.router.url);
  protected readonly inActivities = computed(() => this.url().startsWith('/activity'));

  constructor() {
    this.router.events
      .pipe(filter((e) => e instanceof NavigationEnd), map(() => false))
      .subscribe(() => {
        this.navOpen.set(false);
        this.url.set(this.router.url);
      });
    const wide = window.matchMedia('(min-width: 901px)');
    wide.addEventListener('change', (e) => e.matches && this.navOpen.set(false));
    effect(() => {
      document.body.style.overflow = this.navOpen() ? 'hidden' : '';
    });
  }

  protected pick(event: Event): void {
    this.farm.select((event.target as HTMLSelectElement).value);
  }
}
