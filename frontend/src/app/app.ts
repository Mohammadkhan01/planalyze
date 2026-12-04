import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { AuthService } from './core/auth.service';
import { ENTERPRISE_GROUPS } from './core/enterprises';
import { FarmContext } from './core/farm-context.service';
import { plain } from './core/format';
import { FACE_TIP_KEY } from './core/face-tip';
import { I18n, LANGUAGES } from './core/i18n.service';
import { isNative } from './core/native';
import { passkeysSupported } from './core/passkey';
import { PasskeyService } from './core/passkey.service';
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
  private readonly passkeys = inject(PasskeyService);

  protected readonly groups = ENTERPRISE_GROUPS;
  protected readonly navOpen = signal(false);
  protected readonly activitiesOpen = signal(this.router.url.startsWith('/activity'));
  private readonly url = signal(this.router.url);
  protected readonly inActivities = computed(() => this.url().startsWith('/activity'));

  private readonly offersFace = signal(false);
  private readonly tipDismissed = signal(false);
  protected readonly showFaceTip = computed(
    () => this.offersFace() && !this.tipDismissed() && !this.auth.mustChangePassword() && !this.url().startsWith('/account'),
  );

  constructor() {
    // Offer face sign-in once per person per phone, and only where the server and the browser can do it.
    effect(() => {
      const user = this.auth.user();
      const online = !this.auth.offlineSession();
      this.offersFace.set(false);
      this.tipDismissed.set(false);
      if (!user || !online || isNative() || !passkeysSupported() || this.tipHandled(user.id)) return;
      untracked(() => this.passkeys.enabled().subscribe({ next: (on) => this.offersFace.set(on), error: () => undefined }));
    });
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

  protected dismissFaceTip(): void {
    this.tipDismissed.set(true);
    try {
      localStorage.setItem(`${FACE_TIP_KEY}.${this.auth.user()?.id}`, 'dismissed');
    } catch {
      /* the reminder may show again */
    }
  }

  private tipHandled(userId: string): boolean {
    try {
      return localStorage.getItem(`${FACE_TIP_KEY}.${userId}`) !== null;
    } catch {
      return true;
    }
  }

  protected pick(event: Event): void {
    this.farm.select((event.target as HTMLSelectElement).value);
  }
}
