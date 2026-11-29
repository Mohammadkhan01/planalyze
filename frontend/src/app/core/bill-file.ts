/** Decides from the file's first bytes whether it really is a JPEG, PNG, WebP or PDF, as the server does. */
export async function looksLikeBill(file: Blob): Promise<boolean> {
  const head = new Uint8Array(await file.slice(0, 12).arrayBuffer());
  const at = (offset: number, text: string) => [...text].every((c, i) => head[offset + i] === c.charCodeAt(0));
  if (head[0] === 0xff && head[1] === 0xd8 && head[2] === 0xff) return true;
  if (head[0] === 0x89 && at(1, 'PNG')) return true;
  if (at(0, 'RIFF') && at(8, 'WEBP')) return true;
  return at(0, '%PDF');
}
