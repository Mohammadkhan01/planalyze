import { Pipe, PipeTransform, inject } from '@angular/core';
import { I18n } from './i18n.service';

/**
 * `{{ 'Dashboard' | t }}`. Impure on purpose: it reads the language signal, so views re-render when the language
 * changes. The lookup is a single map read, so the cost is negligible.
 */
@Pipe({ name: 't', pure: false })
export class TPipe implements PipeTransform {
  private readonly i18n = inject(I18n);

  transform(key: string | null | undefined, params?: Record<string, string | number | null | undefined>): string {
    return key ? this.i18n.t(key, params) : '';
  }
}
