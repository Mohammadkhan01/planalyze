import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { OfflineQueue } from '../core/offline-queue.service';
import { SyncBanner } from './sync-banner';

describe('SyncBanner', () => {
  async function render() {
    localStorage.clear();
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const queue = TestBed.inject(OfflineQueue);
    const fixture = TestBed.createComponent(SyncBanner);
    await fixture.whenStable();
    return { fixture, queue, el: fixture.nativeElement as HTMLElement };
  }

  it('is silent when online with nothing waiting', async () => {
    const { el } = await render();
    expect(el.textContent!.trim()).toBe('');
  });

  it('says the phone is offline', async () => {
    const { fixture, queue, el } = await render();
    queue.online.set(false);
    await fixture.whenStable();
    expect(el.textContent).toContain('You are offline');
  });

  it('lists what the server turned down and lets the person dismiss it', async () => {
    const { fixture, queue, el } = await render();
    queue.rejected.set([{ label: 'Stock entry', reason: 'Only 1 kg is in stock.', at: '2026-11-10T00:00:00Z' }]);
    await fixture.whenStable();
    expect(el.textContent).toContain('Stock entry');
    expect(el.textContent).toContain('Only 1 kg is in stock.');

    [...el.querySelectorAll('button')].find((b) => b.textContent!.includes('Dismiss'))!.click();
    await fixture.whenStable();
    expect(el.querySelector('[role=alert]')).toBeNull();
  });
});
