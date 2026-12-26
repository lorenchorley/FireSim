// Pictures of the looks page in the container's browser (it draws in software: small pictures).
//   node shoot.mjs PAGE.html OUT_FOLDER NAME=HASH ...      for example  near=looks=g4,g9&view=near&t=900
// W, H: size (480 x 270). WAIT: seconds the picture moves before it is taken (3).
import { mkdirSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import { chromium } from '@playwright/test';

const [page0, out, ...jobs] = process.argv.slice(2);
mkdirSync(out, { recursive: true });
const browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
let bad = 0;
for (const job of jobs) {
  const name = job.slice(0, job.indexOf('='));
  const hash = job.slice(job.indexOf('=') + 1);
  const page = await browser.newPage({ viewport: { width: Number(process.env.W ?? 480), height: Number(process.env.H ?? 270) } });
  page.on('pageerror', (e) => (bad++, console.log(name, 'ERROR', e.message)));
  page.on('console', (m) => ['error', 'warning'].includes(m.type()) && console.log(name, m.type(), m.text().slice(0, 1500)));
  await page.goto(`${pathToFileURL(page0).href}#bar=0&${hash}`);
  await page.waitForFunction(() => window.__looksPage, null, { timeout: 120_000 }).catch(async () => console.log(name, 'not ready:', await page.textContent('#facts')));
  const looks = new URLSearchParams(hash).get('looks');
  if (looks !== '') await page.waitForFunction(() => { const s = window.__looksPage?.map.lookStats(); return s && s.drawn.length > 0 && s.drawn.length === s.on.length; }, null, { timeout: 120_000 }).catch(() => (bad++, console.log(name, 'the look was never drawn')));
  await page.waitForTimeout(1000 * Number(process.env.WAIT ?? 3));
  await page.evaluate(() => window.__looksPage?.view.renderNow());
  await page.screenshot({ path: `${out}/${name}.png`, timeout: 120_000 });
  console.log(name, JSON.stringify(await page.evaluate(() => window.__looksPage?.map.lookStats())));
  await page.close();
}
await browser.close();
process.exitCode = bad ? 1 : 0;
