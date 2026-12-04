import { isNative } from './native';

/** Hands a downloaded file to the browser's save dialog, or to the phone's share sheet inside the app. */
export function saveFile(blob: Blob, filename: string): void {
  if (isNative()) {
    void shareFile(blob, filename);
    return;
  }
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = filename;
  document.body.appendChild(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 10_000);
}

/** Shows a file the person asked to see: a new tab in a browser, the phone's "open with" sheet in the app. */
export function openFile(blob: Blob, filename: string): void {
  if (isNative()) {
    void shareFile(blob, filename);
    return;
  }
  const url = URL.createObjectURL(blob);
  window.open(url, '_blank', 'noopener');
  setTimeout(() => URL.revokeObjectURL(url), 60_000);
}

async function shareFile(blob: Blob, filename: string): Promise<void> {
  const [{ Filesystem, Directory }, { Share }] = await Promise.all([import('@capacitor/filesystem'), import('@capacitor/share')]);
  const safe = filename.replace(/[^\w.\- ]+/g, '_') || 'farmops-file';
  const written = await Filesystem.writeFile({ path: safe, data: await toBase64(blob), directory: Directory.Cache });
  await Share.share({ title: safe, url: written.uri, dialogTitle: safe });
}

function toBase64(blob: Blob): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).split(',')[1] ?? '');
    reader.onerror = () => reject(reader.error);
    reader.readAsDataURL(blob);
  });
}
