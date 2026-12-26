// Pictures of the plants and a check of the page in Chromium (software drawing is enough).
//   node studies/plants/shots.mjs plants OUT_FOLDER [T1,T4,...] [whole,bark,leaves,burnt,later,simple,...]
//   node studies/plants/shots.mjs page OUT_FOLDER [light,dark,phone,row,ridge,gully,slope,check]
// PLAYWRIGHT_ROOT: folder whose node_modules holds @playwright/test (default: the repository).
import { mkdirSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const here = fileURLToPath(new URL('.', import.meta.url));
const { chromium } = createRequire(join(process.env.PLAYWRIGHT_ROOT || join(here, '../..'), 'package.json'))('@playwright/test');
const [, , what = 'plants', out = join(here, 'shots'), a = '', b = ''] = process.argv;
mkdirSync(out, { recursive: true });
const url = pathToFileURL(process.env.PAGE || join(here, 'plants.html')).href;
const browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'] });
const problems = [];
const open = async (o, hash = '') => {
  const p = await (await browser.newContext({ reducedMotion: 'reduce', ...o })).newPage();
  p.on('pageerror', (e) => problems.push(e.stack));
  p.on('console', (m) => m.type() === 'error' && problems.push(m.text()));
  p.on('request', (r) => /^(file|data|blob):/.test(r.url()) || problems.push(`network: ${r.url()}`));
  await p.goto(url + hash);
  await p.waitForFunction(() => document.documentElement.dataset.ready || document.getElementById('note').textContent, null, { timeout: 60000 });
  return p;
};
const VIEWS = { whole: ['whole', 'green', 0], two: ['whole', 'green', 1], three: ['whole', 'green', 2], bark: ['bark', 'green', 0], leaves: ['leaves', 'green', 0], burnt: ['whole', 'burnt', 0], brown: ['whole', 'brown', 0], later: ['whole', 'later', 0], simple: ['whole', 'green', 0, 1], evening: ['whole', 'green', 0, 0, 'evening'] };

if (what === 'plants') {
  const p = await open({ viewport: { width: 500, height: 400 } }, '#nocards');
  console.log('ready after', await p.evaluate(() => document.documentElement.dataset.ready), 'ms');
  for (const t of await p.evaluate(() => window.plants.triangles())) console.log(t.join('  '));
  const ids = a ? a.split(',') : await p.evaluate(() => window.plants.list.map((x) => x[0]));
  for (const id of ids) for (const v of (b || 'whole,bark').split(',')) {
    const [part, state, shape, detail = 0, light = 'day'] = VIEWS[v];
    const d = await p.evaluate(([i, k, s, n, l, q]) => window.plants.shot(i, k, s, n, l, 480, 640, q), [id, part, state, shape, light, detail]);
    writeFileSync(join(out, `${id}-${v}.jpg`), Buffer.from(d.split(',')[1], 'base64'));
  }
} else {
  const ok = (t, yes) => { console.log(yes ? 'ok  ' : 'BAD ', t); if (!yes) process.exitCode = 1; };
  for (const v of (a || 'light,dark,phone,row,ridge,gully,slope,check').split(',')) {
    const phone = v === 'phone';
    const p = await open({ viewport: phone ? { width: 390, height: 844 } : { width: 1280, height: 900 }, colorScheme: v === 'dark' ? 'dark' : 'light' }, ['light', 'phone', 'dark'].includes(v) ? '' : '#nocards');
    if (v === 'check') { await p.locator('#reserve').scrollIntoViewIfNeeded(); await p.screenshot({ path: join(out, 'page-reserve.jpg'), type: 'jpeg', quality: 85 }); console.log((await p.locator('#reserve').innerHTML()).slice(0, 700), problems.join()); }
    const shot = (n, o = {}) => p.screenshot({ path: join(out, `page-${n}.jpg`), type: 'jpeg', quality: 85, ...o });
    if (['light', 'dark', 'phone'].includes(v)) {
      await p.waitForFunction(() => document.documentElement.dataset.cards === '0', null, { timeout: 200000 });
      await shot(v, { fullPage: v === 'light' });
      if (phone) { await p.locator('#cards').scrollIntoViewIfNeeded(); await shot('phone-cards'); }
      ok(`${v}: no sideways scrolling`, await p.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
    } else if (v === 'check') {
      ok('a card for each plant', await p.evaluate(() => document.querySelectorAll('.card[data-id]').length === window.plants.list.length));
      const c = p.locator('.card[data-id=T4]');
      await c.getByRole('radio', { name: 'Keep' }).check({ force: true });
      await p.locator('#reserve li').nth(1).locator('input[value=maybe]').check({ force: true });
      await p.reload(); await p.waitForFunction(() => document.documentElement.dataset.ready);
      ok('choices are kept', (await p.locator('#tally').textContent()).startsWith('1 keep'));
      await p.locator('#copy').click();
      const t = await p.locator('#text').inputValue();
      ok('the text', t.startsWith('My choices for the plants') && /Keep:\n- T4 /.test(t) && /Maybe:\n- R2 /.test(t) && /Not chosen yet:\n- T1 /.test(t));
      await p.locator('.card[data-id=T4] .view').click(); await p.waitForTimeout(400);
      ok('a card opens its plant', (await p.locator('#who').textContent()).startsWith('T4 '));
      for (const s of ['burnt', 'brown', 'later', 'green']) { await p.locator(`[data-state=${s}]`).click(); await p.waitForTimeout(300); ok(`state ${s}`, (await p.locator(`[data-state=${s}]`).getAttribute('aria-pressed')) === 'true'); }
      for (const s of ['bark', 'leaves', 'whole']) { await p.locator(`[data-part=${s}]`).click(); await p.waitForTimeout(300); }
      const n = await p.evaluate(() => { let k = 0; const f = WebGL2RenderingContext.prototype.drawElements; WebGL2RenderingContext.prototype.drawElements = function (...x) { k++; return f.apply(this, x); }; return new Promise((r) => setTimeout(() => r(k), 1200)); });
      ok('nothing is drawn while nothing moves', n === 0);
    } else {
      await p.locator(`[data-mode=${v}]`).click(); await p.waitForTimeout(300);
      await p.waitForFunction((m) => document.documentElement.dataset.drawn?.startsWith(m), v, { timeout: 60000 });
      await p.locator('.show').scrollIntoViewIfNeeded(); await p.locator('.show').screenshot({ path: join(out, `page-${v}.jpg`), type: 'jpeg', quality: 88 });
      console.log(v, await p.evaluate(() => document.documentElement.dataset.drawn));
    }
    await p.context().close();
  }
}
await browser.close();
if (problems.length) { console.log('PROBLEMS', [...new Set(problems)].join('\n').slice(0, 3000)); process.exitCode = 1; }
