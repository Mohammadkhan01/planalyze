import { Component, inject, input } from '@angular/core';
import { I18n, LANGUAGES } from './i18n.service';
import { TPipe } from './t.pipe';

@Component({
  selector: 'app-language-switch',
  imports: [TPipe],
  template: `
    <div class="lang-switch" role="group" [attr.aria-label]="'Language' | t">
      @for (l of languages; track l.code) {
        <button type="button" [class.on]="i18n.lang() === l.code" [attr.aria-pressed]="i18n.lang() === l.code" [attr.lang]="l.code" [attr.aria-label]="l.label" (click)="i18n.set(l.code)">
          {{ compact() ? l.short : l.label }}
        </button>
      }
    </div>
  `,
  styles: `
    .lang-switch {
      display: inline-flex;
      border: 1px solid var(--border, #d6dccf);
      border-radius: 999px;
      padding: 2px;
      background: var(--surface, #fff);
      width: 100%;
    }
    button {
      flex: 1;
      border: 0;
      background: transparent;
      border-radius: 999px;
      padding: 6px 10px;
      font: inherit;
      font-size: 0.85rem;
      cursor: pointer;
      color: inherit;
    }
    button.on {
      background: var(--accent, #2f6b3b);
      color: #fff;
      font-weight: 600;
    }
    button:focus-visible {
      outline: 2px solid var(--accent, #2f6b3b);
      outline-offset: 2px;
    }
  `,
})
export class LanguageSwitch {
  protected readonly i18n = inject(I18n);
  protected readonly languages = LANGUAGES;
  readonly compact = input(false);
}
