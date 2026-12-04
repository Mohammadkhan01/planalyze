import { Router } from '@angular/router';
import { isNative } from './native';

/** Makes the app behave like a phone app: system back button, status bar. Does nothing in a browser. */
export async function initNative(router: Router): Promise<void> {
  if (!isNative()) return;
  document.documentElement.classList.add('native');

  const [{ App }, { StatusBar, Style }] = await Promise.all([import('@capacitor/app'), import('@capacitor/status-bar')]);

  await App.addListener('backButton', ({ canGoBack }) => {
    const open = document.querySelector<HTMLDialogElement>('dialog[open]');
    if (open) {
      open.close();
      return;
    }
    if (canGoBack && router.url !== '/' && router.url !== '/login') history.back();
    else void App.exitApp();
  });

  try {
    await StatusBar.setStyle({ style: Style.Dark });
    await StatusBar.setBackgroundColor({ color: '#1f7a4d' });
  } catch {
    /* iOS has no status bar colour */
  }
}
