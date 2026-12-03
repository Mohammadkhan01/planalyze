// Lists English UI text that has no Bangla translation yet. Run: npm run i18n:check
// It finds text passed through the `t` pipe or `i18n.t(...)`, plus the plain strings that pages hand to those.
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';

const root = new URL('../src/app/', import.meta.url).pathname;
const files = [];
(function walk(dir) {
  for (const name of readdirSync(dir)) {
    const full = join(dir, name);
    if (statSync(full).isDirectory()) walk(full);
    else if (/\.(ts|html)$/.test(name) && !/\.spec\.ts$/.test(name) && !name.endsWith('translations.ts')) files.push(full);
  }
})(root);

const source = readFileSync(join(root, 'core/translations.ts'), 'utf8');
const known = new Set([...source.matchAll(/^\s*(?:'((?:[^'\\]|\\.)*)'|"((?:[^"\\]|\\.)*)"|([A-Za-z][\w]*))\s*:/gm)].map((m) => (m[1] ?? m[2] ?? m[3]).replace(/\\(['"])/g, '$1')));

const found = new Map();
const add = (text, file) => {
  const key = text.replace(/\\'/g, "'");
  if (!/[A-Za-z]{3}/.test(key) || /^[a-z0-9_./:#-]+$/.test(key) || key.includes('${')) return;
  if (!found.has(key)) found.set(key, file.replace(root, ''));
};

for (const file of files) {
  const text = readFileSync(file, 'utf8');
  if (file.endsWith('.html')) {
    for (const m of text.matchAll(/'((?:[^'\\]|\\.)*)'\s*\|\s*t\b/g)) add(m[1], file);
    for (const m of text.matchAll(/\bt\(\s*'((?:[^'\\]|\\.)*)'/g)) add(m[1], file);
    for (const m of text.matchAll(/\?\s*\(?\s*'((?:[^'\\]|\\.)*)'\s*\|\s*t/g)) add(m[1], file);
    for (const m of text.matchAll(/<app-help-tip\s+text="([^"]+)"/g)) add(m[1], file);
    for (const m of text.matchAll(/>\s*([A-Z][A-Za-z ,.'()-]{2,})\s*</g)) add(m[1].trim(), file);
  } else {
    for (const m of text.matchAll(/\bt\(\s*'((?:[^'\\]|\\.)*)'/g)) add(m[1], file);
    for (const m of text.matchAll(/'((?:[^'\\]|\\.)*)'\s*\|\s*t\b/g)) add(m[1], file);
    for (const m of text.matchAll(/\b(?:error|formError|notice|fileError|draftError|billError)\.set\(\s*'((?:[^'\\]|\\.)*)'/g)) add(m[1], file);
    for (const m of text.matchAll(/\breturn\s+'((?:[^'\\]|\\.)*)'/g)) add(m[1], file);
    for (const m of text.matchAll(/:\s*'([A-Z](?:[^'\\]|\\.){2,})'/g)) add(m[1], file);
  }
}
for (const m of readFileSync(join(root, 'core/api-error.ts'), 'utf8').matchAll(/'((?:[^'\\]|\\.)*)'/g)) add(m[1], 'core/api-error.ts');

for (const line of readFileSync(new URL('./backend-errors.txt', import.meta.url), 'utf8').split('\n')) {
  const text = line.trim().replace(/^\$?"/, '').replace(/"$/, '');
  if (text && !text.startsWith('//')) add(text.replace(/\{[^}]*\}/g, (m) => m), 'backend');
}

const notText = new Set(['@angular/common/http', 'English', 'HalfDay', 'PDF', 'POST', 'Sale']);
const missing = [...found].filter(([k]) => !known.has(k) && !notText.has(k)).sort(([a], [b]) => a.localeCompare(b));
for (const [key, file] of missing) console.log(`${file}\t${key}`);
console.error(`\n${missing.length} of ${found.size} texts have no Bangla translation.`);
if (process.argv.includes('--strict') && missing.length > 0) process.exit(1);
