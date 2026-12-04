import { Capacitor } from '@capacitor/core';

/** True inside the Android or iOS app, false in a browser. */
export function isNative(): boolean {
  return Capacitor.isNativePlatform();
}

const SERVER_KEY = 'farmops.server';

/** The farm server the app talks to. A browser uses the address it was loaded from, so it needs no setting. */
export function serverUrl(): string | null {
  try {
    return localStorage.getItem(SERVER_KEY);
  } catch {
    return null;
  }
}

export function saveServerUrl(url: string | null): void {
  try {
    if (url) localStorage.setItem(SERVER_KEY, url);
    else localStorage.removeItem(SERVER_KEY);
  } catch {
    /* storage can be unavailable; the person is asked again next time */
  }
}

/** Turns what someone typed ("farm.example.com", "http://192.168.0.5:5187/") into an address, or null if it is not one. */
export function normaliseServerUrl(input: string): string | null {
  let text = input.trim();
  if (!text) return null;
  if (!/^[a-z][a-z0-9+.-]*:\/\//i.test(text)) text = `https://${text}`;
  try {
    const url = new URL(text);
    if (url.protocol !== 'https:' && url.protocol !== 'http:') return null;
    if (!url.hostname) return null;
    return url.origin;
  } catch {
    return null;
  }
}

/** "/api/v1/farms" becomes "https://farm.example.com/api/v1/farms" in the app and stays as it is in a browser. */
export function apiUrl(path: string): string {
  if (!isNative()) return path;
  return `${serverUrl() ?? ''}${path}`;
}

const TOKEN_KEY = 'farmops.refresh';

/**
 * The app has no HttpOnly cookie to rely on, so its refresh token lives in the phone's secure storage (Keystore on
 * Android, Keychain on iOS). A browser keeps using the cookie and these do nothing.
 */
export const refreshTokenStore = {
  async get(): Promise<string | null> {
    if (!isNative()) return null;
    try {
      const { SecureStoragePlugin } = await import('capacitor-secure-storage-plugin');
      return (await SecureStoragePlugin.get({ key: TOKEN_KEY })).value || null;
    } catch {
      return null;
    }
  },
  async set(token: string): Promise<void> {
    if (!isNative()) return;
    const { SecureStoragePlugin } = await import('capacitor-secure-storage-plugin');
    await SecureStoragePlugin.set({ key: TOKEN_KEY, value: token });
  },
  async clear(): Promise<void> {
    if (!isNative()) return;
    try {
      const { SecureStoragePlugin } = await import('capacitor-secure-storage-plugin');
      await SecureStoragePlugin.remove({ key: TOKEN_KEY });
    } catch {
      /* nothing was stored */
    }
  },
};
