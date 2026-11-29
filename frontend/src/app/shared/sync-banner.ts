import { Component, inject } from '@angular/core';
import { I18n } from '../core/i18n.service';
import { OfflineQueue } from '../core/offline-queue.service';
import { plain } from '../core/format';
import { TPipe } from '../core/t.pipe';

/** Tells the user, plainly, what is waiting on the phone and what the server turned down. */
@Component({
  selector: 'app-sync-banner',
  imports: [TPipe],
  template: `
    @if (!queue.online()) {
      <div class="alert warn sync" role="status">
        {{ 'You are offline. You can keep working: entries are saved on this phone and sent when you are back online.' | t }}
      </div>
    }
    @if (queue.pending() > 0) {
      <div class="alert warn sync" role="status">
        {{ queue.pending() === 1 ? ('1 entry is saved on this phone and waiting to be sent.' | t) : i18n.t('{n} entries are saved on this phone and waiting to be sent.', { n: plain(queue.pending()) }) }}
        @if (queue.online()) {
          <button type="button" class="btn small" (click)="queue.flush()">{{ 'Send now' | t }}</button>
        }
      </div>
    }
    @if (queue.rejected().length > 0) {
      <div class="alert error sync" role="alert">
        <strong>{{ 'The server did not accept these saved entries:' | t }}</strong>
        <ul>
          @for (r of queue.rejected(); track $index) { <li>{{ r.label | t }}: {{ r.reason | t }}</li> }
        </ul>
        <button type="button" class="btn small" (click)="queue.dismissRejected()">{{ 'Dismiss' | t }}</button>
      </div>
    }
  `,
  styles: `
    .sync { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 12px; margin-bottom: 12px; }
    .sync ul { margin: 0; padding-left: 18px; flex-basis: 100%; }
  `,
})
export class SyncBanner {
  protected readonly queue = inject(OfflineQueue);
  protected readonly i18n = inject(I18n);
  protected readonly plain = plain;
}
