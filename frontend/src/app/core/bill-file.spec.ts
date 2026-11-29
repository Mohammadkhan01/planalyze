import { looksLikeBill } from './bill-file';

const blob = (bytes: number[]) => new Blob([new Uint8Array(bytes)]);
const text = (s: string) => [...s].map((c) => c.charCodeAt(0));

describe('looksLikeBill', () => {
  it('accepts JPEG, PNG, WebP and PDF by their first bytes', async () => {
    expect(await looksLikeBill(blob([0xff, 0xd8, 0xff, 0xe0, 0, 0, 0, 0, 0, 0, 0, 0]))).toBe(true);
    expect(await looksLikeBill(blob([0x89, ...text('PNG'), 0x0d, 0x0a, 0x1a, 0x0a]))).toBe(true);
    expect(await looksLikeBill(blob([...text('RIFF'), 1, 2, 3, 4, ...text('WEBP')]))).toBe(true);
    expect(await looksLikeBill(blob(text('%PDF-1.7')))).toBe(true);
  });

  it('refuses a text file that has only been renamed', async () => {
    expect(await looksLikeBill(blob(text('just some words')))).toBe(false);
    expect(await looksLikeBill(blob([]))).toBe(false);
  });
});
