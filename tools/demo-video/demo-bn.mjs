import puppeteer from 'puppeteer-core';

const DRY = process.env.DRY === '1';
const base = 'http://localhost:4281';
const wait = (ms) => new Promise((r) => setTimeout(r, DRY ? Math.min(ms, 250) : ms));

const browser = await puppeteer.launch({
  executablePath: '/usr/local/bin/google-chrome',
  userDataDir: '/tmp/pp/prof',
  headless: DRY ? 'new' : false,
  defaultViewport: DRY ? { width: 1440, height: 900 } : null,
  ignoreDefaultArgs: ['--enable-automation'],
  args: ['--no-sandbox', '--no-first-run', '--disable-infobars', '--test-type', '--noerrdialogs', '--disable-session-crashed-bubble', '--password-store=basic', '--incognito', '--disable-features=PasswordLeakDetection,PasswordManagerOnboarding',
    ...(DRY ? [] : ['--kiosk', '--force-device-scale-factor=1.33', '--window-position=0,0', '--window-size=1920,1200'])],
});
const [page] = await browser.pages();
page.on('dialog', (d) => d.accept());
page.on('pageerror', (e) => console.log('  [pageerror]', e.message));

const cdp = await page.createCDPSession();
await cdp.send('WebAuthn.enable');
await cdp.send('WebAuthn.addVirtualAuthenticator', {
  options: { protocol: 'ctap2', transport: 'internal', hasResidentKey: true, hasUserVerification: true, isUserVerified: true, automaticPresenceSimulation: true },
});

const OVERLAY = () => {
  if (document.getElementById('demo-caption')) return;
  const style = document.createElement('style');
  style.textContent = `
    #demo-caption{position:fixed;left:50%;bottom:28px;transform:translateX(-50%);max-width:min(1100px,88vw);z-index:2147483646;
      background:rgba(17,24,39,.92);color:#fff;font:600 21px/1.35 system-ui,'Noto Sans Bengali',sans-serif;padding:14px 24px;border-radius:14px;text-align:center;
      pointer-events:none;transition:opacity .25s;opacity:0}
    #demo-caption small{display:block;font-weight:400;font-size:16px;opacity:.8;margin-top:4px}
    #demo-cursor{position:fixed;left:0;top:0;width:26px;height:26px;z-index:2147483647;pointer-events:none;margin:-3px 0 0 -3px;
      filter:drop-shadow(0 1px 2px rgba(0,0,0,.45))}
    .demo-ripple{position:fixed;width:18px;height:18px;margin:-9px 0 0 -9px;border-radius:50%;border:3px solid #1f7a4d;z-index:2147483646;pointer-events:none;
      animation:demo-r .55s ease-out forwards}
    @keyframes demo-r{to{transform:scale(3.2);opacity:0}}
    #demo-card{position:fixed;inset:0;z-index:2147483645;background:#14532d;color:#fff;display:grid;place-content:center;text-align:center;gap:14px;
      font-family:system-ui,'Noto Sans Bengali',sans-serif;transition:opacity .4s}
    #demo-card h1{font-size:52px;margin:0}#demo-card p{font-size:24px;margin:0;opacity:.9}`;
  document.head.appendChild(style);
  const cap = document.createElement('div');
  cap.id = 'demo-caption';
  document.body.appendChild(cap);
  const cur = document.createElement('div');
  cur.id = 'demo-cursor';
  cur.innerHTML = '<svg viewBox="0 0 24 24" width="26" height="26"><path d="M4 2l15 9-6.5 1.6L9.5 19z" fill="#fff" stroke="#111" stroke-width="1.5" stroke-linejoin="round"/></svg>';
  cur.style.transform = 'translate(' + (window.__mx ?? 700) + 'px,' + (window.__my ?? 400) + 'px)';
  document.body.appendChild(cur);
  document.addEventListener('mousemove', (e) => {
    window.__mx = e.clientX; window.__my = e.clientY;
    cur.style.transform = 'translate(' + e.clientX + 'px,' + e.clientY + 'px)';
  }, true);
  document.addEventListener('mousedown', (e) => {
    const r = document.createElement('div');
    r.className = 'demo-ripple'; r.style.left = e.clientX + 'px'; r.style.top = e.clientY + 'px';
    document.body.appendChild(r); setTimeout(() => r.remove(), 700);
  }, true);
};
await page.evaluateOnNewDocument(`window.addEventListener('DOMContentLoaded', () => (${OVERLAY.toString()})());`);

import fs from 'node:fs';
const NARR = JSON.parse(fs.readFileSync('/tmp/pp/narr-index-bn.json', 'utf8'));
let T0 = null;
const NLOG = [];
const BN = JSON.parse(fs.readFileSync('/tmp/pp/bn.json', 'utf8'));
const mark = (key) => {
  const n = NARR[key];
  if (!n || DRY) return 0;
  if (T0 === null) T0 = Date.now();
  NLOG.push({ t: (Date.now() - T0) / 1000, file: n.file, dur: n.dur, key });
  fs.writeFileSync('/tmp/pp/narr-log-bn.json', JSON.stringify(NLOG, null, 1));
  return n.dur * 1000 + 600;
};
let shot = 0;
const ensure = () => page.evaluate(OVERLAY);
const say = async (text, ms = 3500, sub = '') => {
  const spoken = text;
  text = BN[spoken]?.cap || text;
  await ensure();
  await page.evaluate((t, s) => {
    const c = document.getElementById('demo-caption');
    c.innerHTML = t + (s ? `<small>${s}</small>` : '');
    c.style.opacity = t ? '1' : '0';
  }, text, sub);
  if (DRY) await page.screenshot({ path: `/tmp/pp/demo/${String(++shot).padStart(2, '0')}.png` });
  const need = mark(spoken);
  await wait(Math.max(ms, need));
};
const hush = () => page.evaluate(() => { const c = document.getElementById('demo-caption'); if (c) c.style.opacity = '0'; });
const settle = async () => { try { await page.waitForNetworkIdle({ idleTime: 500, timeout: 8000 }); } catch {} };

async function moveTo(handle) {
  await handle.evaluate((el) => el.scrollIntoView({ block: 'center', behavior: 'instant' }));
  await wait(250);
  const box = await handle.boundingBox();
  if (!box) throw new Error('element not visible');
  await ensure();
  await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2, { steps: DRY ? 2 : 28 });
  await wait(350);
}
async function click(selector) {
  const h = await page.waitForSelector(selector, { visible: true, timeout: 8000 });
  await moveTo(h);
  await page.mouse.click(...(await (async () => { const b = await h.boundingBox(); return [b.x + b.width / 2, b.y + b.height / 2]; })()));
  await wait(450);
}
async function clickText(sel, text, { exact = false } = {}) {
  for (let i = 0; i < 20; i++) {
    const h = await page.evaluateHandle((s, t, ex) => [...document.querySelectorAll(s)].find((x) => x.offsetParent && (ex ? x.textContent.trim() === t : x.textContent.trim().startsWith(t))) ?? null, sel, text, exact);
    const el = h.asElement();
    if (el) {
      await moveTo(el);
      const b = await el.boundingBox();
      await page.mouse.click(b.x + b.width / 2, b.y + b.height / 2);
      await wait(450);
      return;
    }
    await wait(300);
  }
  throw new Error(`no ${sel} with text "${text}"`);
}
async function type(selector, text, delay = 55) {
  await click(selector);
  await page.keyboard.down('Control'); await page.keyboard.press('KeyA'); await page.keyboard.up('Control');
  await page.type(selector, text, { delay: DRY ? 0 : delay });
  await wait(300);
}
async function scroll(total, steps = 24) {
  for (let i = 0; i < steps; i++) { await page.mouse.wheel({ deltaY: total / steps }); await wait(DRY ? 0 : 60); }
}
async function card(title, sub, ms = 3500, key = '') {
  await ensure();
  await page.evaluate((t, s) => {
    document.getElementById('demo-card')?.remove();
    const d = document.createElement('div');
    d.id = 'demo-card';
    d.innerHTML = `<h1>${t}</h1><p>${s}</p>`;
    document.body.appendChild(d);
  }, title, sub);
  if (DRY) await page.screenshot({ path: `/tmp/pp/demo/${String(++shot).padStart(2, '0')}.png` });
  const need = mark(key);
  await wait(Math.max(ms, need));
}
const dropCard = async () => { await page.evaluate(() => { const d = document.getElementById('demo-card'); if (d) { d.style.opacity = '0'; setTimeout(() => d.remove(), 450); } }); await wait(600); };
const nav = async (text) => { await clickText('nav a.item', text); await settle(); await wait(500); };
const has = (t) => page.evaluate((x) => document.body.innerText.includes(x), t);
const check = (name, ok) => { console.log(ok ? 'ok  ' : 'FAIL', name); if (!ok) process.exitCode = 1; };

if (process.env.PROBE) { await page.goto(base + '/login', { waitUntil: 'networkidle0' }); await card('FarmOps', 'probe'); await wait(1500); await dropCard(); await say('The owner signs in.', 1500); await type('#email', 'demo@farmops.local'); await wait(1000); console.log('probe ready'); await wait(Number(process.env.PROBE)); await browser.close(); process.exit(0); }
// ---------------------------------------------------------------- script
await page.goto(base + '/login', { waitUntil: 'networkidle0' });
await card('FarmOps', 'প্রতিটি খরচ একবার লিখুন। দেখুন প্রতিটি পুকুর, শেড ও জমি কত আয় করছে।<br><br>হুজাইফ ও মানহা ফার্মের একটি মিশ্র খামারের ভ্রমণ', 4500, 'card:start');
await dropCard();

// 1. owner signs in
await say('The owner signs in.', 1500);
await type('#email', 'demo@farmops.local');
await type('#password', 'Demo-pass-123');
await click('button[type=submit]');
await settle();
await wait(800);

await page.evaluate(() => [...document.querySelectorAll('button')].find((b) => b.textContent.trim() === 'Not now')?.click());
// 2. dashboard
await say('The dashboard shows profit and cost for every activity, and what needs attention today.', 4000);
await scroll(700);
await wait(2500);
await say('Charts show profit and loss by batch, spending by category, and when running batches will reach profit.', 4000);
await scroll(700);
await wait(2000);
await scroll(-1400, 12);
await hush();

// 3. activity
await clickText('button.item.parent', 'Activities');
await wait(500);
await clickText('nav a.item.child', 'Poultry');
await settle();
await say('Each activity lists its running batches: what was spent, what was earned, and profit so far.', 4500);
await scroll(500);
await wait(1500);
await scroll(-500, 10);

// 4. expense in own words
await nav('Expenses');
await say('Record a cost once. Describe it in your own words, in Bangla or English.', 3000);
await type('#ai-text', 'paid 9000 electricity bill today', 60);
await clickText('button', 'Fill the form');
await settle();
await wait(800);
await say('FarmOps fills in the form. You check it, then save.', 3500);
await page.evaluate(() => document.getElementById('e-amount')?.scrollIntoView({ block: 'center', behavior: 'smooth' }));
await wait(2500);
check('expense draft filled amount', (await page.$eval('#e-amount', (e) => e.value)) === '9000');
await clickText('button[type=submit]', 'Save');
await settle();
await wait(1000);
await say('A shared cost, such as electricity, is split across the ponds, sheds and plots that used it.', 3000);
{
  const row = await page.evaluateHandle(() => [...document.querySelectorAll('tbody tr')].find((r) => r.innerText.includes('Electricity') && r.innerText.includes('9,000')) ?? null);
  check('new electricity row is in the register', !!row.asElement());
  const btn = await row.evaluateHandle((r) => [...r.querySelectorAll('button')].find((b) => b.textContent.includes('How was this split')));
  await moveTo(btn.asElement());
  const b = await btn.asElement().boundingBox();
  await page.mouse.click(b.x + b.width / 2, b.y + b.height / 2);
  await wait(1200);
}
await say('Every taka is accounted for, line by line. No spreadsheet.', 4500);
await clickText('dialog[open] button', 'Close');
await hush();

// 5. batch performance
await nav('Batch performance');
await say('Batch performance: death rate, feed conversion, and what each kg, egg or litre cost you.', 5000);
await scroll(500);
await wait(1500);

// 6. animals
await nav('Animals');
await say('Every cow and goat has its own record: breed, parents, weight, milk and calving.', 3500);
await clickText('a', 'B-01');
await settle();
await say('Weight over time and daily gain. A cow shows her milk per day and expected calving date the same way.', 4500);
await scroll(600);
await wait(1800);
await nav('Eid sale planner');
await say('The Eid planner projects each animal\'s weight at the sale date, with expected price, cost and profit.', 5500);
await scroll(500);
await wait(1500);

// 7. money
await nav('Buyers');
await say('Buyers: who still owes money, and a statement for each.', 4000);
await nav('Cash book');
await say('The cash book shows cash, bank and bKash accounts, built from sales, expenses and payments.', 4500);
await hush();

// 8. Bangla
await say('One tap changes the whole app to Bangla.', 2200);
await clickText('.lang button, .topbar-lang button', 'বাং');
await wait(2200);
await nav('ড্যাশবোর্ড');
await wait(3500);
await clickText('.topbar-lang button', 'EN');
await wait(800);

// 9. worker
await hush();
await clickText('button', 'Sign out', { exact: true });
await settle();
await say('Now a worker. Workers see only their daily routine, never the money.', 3500);
await type('#email', 'worker@farmops.local');
await type('#password', 'Demo-pass-123');
await click('button[type=submit]');
await settle();
await wait(1000);
check('worker on routine', page.url().includes('/routine'));
await hush();
await say('The routine is the day\'s checklist. The worker ticks each job when it is done.', 3500);
const tick = await page.evaluateHandle(() => [...document.querySelectorAll('input[type=checkbox], button[role=checkbox], .task button')].find((x) => x.offsetParent && !x.checked && !x.closest('.done')) ?? null);
if (tick.asElement()) { await moveTo(tick.asElement()); const b = await tick.asElement().boundingBox(); await page.mouse.click(b.x + b.width / 2, b.y + b.height / 2); await settle(); await wait(1500); }
await hush();

// 10. collect milk
await nav('Collect');
await say('Collect: milk, eggs and vegetables as they come in.', 3000);
await clickText('button.kind', 'Milk');
await type('#c-qty', '40');
{
  await moveTo(await page.$('#c-cycle'));
  const v = await page.evaluate(() => [...document.querySelectorAll('#c-cycle option')].find((o) => o.textContent.includes('Dairy cows'))?.value);
  await page.select('#c-cycle', v);
  await wait(600);
}
await say('If the milk goes to a bepary, enter the buyer, the rate and the money received now.', 3500);
await clickText('label.check', 'Given to a buyer');
await type('#c-buyer', 'Karim Bepary');
await type('#c-rate', '60');
await type('#c-recv', '1500');
await say('40 litres at 60 is 2,400. 1,500 received, so 900 is still due from Karim.', 4000);
await clickText('button[type=submit]', 'Save');
await settle();
await wait(1500);
check('milk saved', await has('Karim Bepary'));
await say('Saved. The sale, the buyer\'s balance and the batch\'s profit all update by themselves.', 4000);
await hush();

// 11. face sign-in
await say('Workers can sign in with their face or fingerprint instead of typing a password.', 3500);
await clickText('a.btn', 'Set up');
await settle();
await clickText('button', 'Set up on this phone');
await settle();
await wait(1500);
check('device registered', await has('can now sign you in'));
await say('The phone checks the face. FarmOps never sees it or stores it.', 4000);
await hush();
await clickText('button', 'Sign out', { exact: true });
await settle();
await say('Next time, the worker opens the login screen and taps one button.', 3500);
await clickText('button', 'Sign in with face or fingerprint');
await settle();
await wait(1500);
check('face sign-in worked', page.url().includes('/routine'));
await say('Signed in. On a real phone, the phone\'s face or fingerprint prompt appears at this step.', 4000);
await hush();

// 12. back to owner
await clickText('button', 'Sign out', { exact: true });
await settle();
await say('Back as the owner.', 1800);
await type('#email', 'demo@farmops.local');
await type('#password', 'Demo-pass-123');
await click('button[type=submit]');
await settle();
await nav('Buyers');
await page.evaluate(() => [...document.querySelectorAll('button')].find((b) => b.textContent.trim() === 'Not now')?.click());
check('Karim Bepary owes 900', await page.evaluate(() => [...document.querySelectorAll('tbody tr')].some((r) => r.innerText.includes('Karim Bepary') && r.innerText.includes('900'))));
await say('Karim Bepary\'s 900 taka is already here, from the worker\'s Collect entry.', 3500);
{
  const row = await page.evaluateHandle(() => [...document.querySelectorAll('tbody tr')].find((r) => r.innerText.includes('Karim Bepary')) ?? null);
  const btn = await row.evaluateHandle((r) => [...r.querySelectorAll('button')].find((b) => b.textContent.trim() === 'Statement'));
  await moveTo(btn.asElement());
  const b = await btn.asElement().boundingBox();
  await page.mouse.click(b.x + b.width / 2, b.y + b.height / 2);
  await settle();
  await wait(1000);
}
await say('Every sale and payment for this buyer, ready to share.', 3500);
await hush();
await clickText('dialog button', 'Close');
await wait(500);
await card('FarmOps', 'একবার লিখুন। সব জায়গায় লাভ দেখুন।<br><br>বাংলা ও ইংরেজি  -  ইন্টারনেট ছাড়াও চলে  -  কর্মীরা টাকার হিসাব দেখেন না', 5000, 'card:end');
await wait(600);
await browser.close();
