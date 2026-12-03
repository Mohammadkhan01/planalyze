import { Component, ElementRef, HostListener, inject, input, signal } from '@angular/core';
import { I18n } from '../core/i18n.service';
import { Icon } from './icon';

/** A small "?" that explains a term in plain words. Opens on tap or click and closes on Escape or a tap elsewhere. */
@Component({
  selector: 'app-help-tip',
  imports: [Icon],
  template: `
    <button type="button" class="tip-btn" [attr.aria-expanded]="open()" [attr.aria-label]="i18n.t('What does this mean?')" (click)="toggle($event)">
      <app-icon name="help" [size]="14" />
    </button>
    @if (open()) { <span class="tip" role="note">{{ i18n.t(text()) }}</span> }
  `,
  styles: `
    :host { position: relative; display: inline-flex; vertical-align: middle; margin-left: 4px; }
    .tip-btn { display: inline-grid; place-items: center; width: 20px; height: 20px; padding: 0; border-radius: 99px; border: 1px solid var(--border); background: var(--surface-2); color: var(--muted); cursor: pointer; }
    .tip-btn:hover, .tip-btn[aria-expanded='true'] { color: var(--accent); border-color: var(--accent); }
    .tip { position: absolute; z-index: 20; top: calc(100% + 6px); left: 0; width: max-content; max-width: min(280px, 70vw); padding: 10px 12px; border-radius: 10px; background: var(--text); color: var(--bg); font-size: 13px; font-weight: 450; line-height: 1.45; text-transform: none; letter-spacing: 0; text-align: left; white-space: normal; }
  `,
})
export class HelpTip {
  protected readonly i18n = inject(I18n);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly text = input.required<string>();
  protected readonly open = signal(false);

  protected toggle(event: Event): void {
    event.preventDefault();
    event.stopPropagation();
    this.open.update((v) => !v);
  }

  @HostListener('document:click', ['$event'])
  protected outside(event: Event): void {
    if (this.open() && !this.host.nativeElement.contains(event.target as Node)) this.open.set(false);
  }

  @HostListener('document:keydown.escape')
  protected escape(): void {
    this.open.set(false);
  }
}
