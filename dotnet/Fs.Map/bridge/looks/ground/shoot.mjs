// Pictures of a page of page.mjs in the container's browser, which draws in software. One page for all pictures of one time of day: the forest is placed once.
//   node bridge/looks/ground/shoot.mjs PAGE.html OUT_FOLDER NAME=HASH ...      for example  a=looks=g16,j12&cam=above&t=1800
// W, H: size (640 x 360). WAIT: seconds that the picture moves before it is taken (2).
import { mkdirSync, writeFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import { chromium } from '@playwright/test';

const [file, out, ...jobs] = process.argv.slice(2);
mkdirSync(out, { recursive: true });
const browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
let bad = 0;
const pages = new Map();
for (const job of jobs) {
  const name = job.slice(0, job.indexOf('='));
  const want = new URLSearchParams(job.slice(job.indexOf('=') + 1));
  const fixed = new URLSearchParams([...want].filter(([k]) => ['night', 'trees', 'embers', 'quality'].includes(k)));
  const key = fixed.toString();
  if (!pages.has(key)) {
    for (const p of pages.values()) await p.close();
    pages.clear();
    const page = await browser.newPage({ viewport: { width: Number(process.env.W ?? 640), height: Number(process.env.H ?? 360) } });
    page.on('pageerror', (e) => (bad++, console.log(name, 'ERROR', e.message)));
    page.on('console', (m) => ['error', 'warning'].includes(m.type()) && !m.text().includes('KHR_parallel') && console.log(name, m.type(), m.text().slice(0, 1500)));
    await page.goto(`${pathToFileURL(file).href}#bar=0&looks=&detail=0&${key}`);
    await page.waitForFunction(() => window.__looksPage?.cams, null, { timeout: 120_000 });
    pages.set(key, page);
  }
  const t0 = Date.now();
  const got = await pages.get(key).evaluate(async ([w, wait]) => {
    const p = window.__looksPage, q = Object.fromEntries(new URLSearchParams(w)), sleep = (ms) => new Promise((done) => setTimeout(done, ms));
    if (q.t) p.show(p.times().reduce((b, t, i, all) => (Math.abs(t - q.t) < Math.abs(all[b] - q.t) ? i : b), 0));
    p.map.setLayers({ overlay: q.layer || 'none' });
    const looks = (q.looks ?? '').split(',').filter(Boolean);
    p.map.setLooks(looks);
    p.view.displayTime = p.view.timeTo;
    if (q.cam) p.cams[q.cam](q);
    else p.look(q.view ?? 'near');
    // still=1: nothing moves, so two pictures of the same things are the same to the last point.
    if (q.still) Object.defineProperty(p.view.u.uClock, 'value', { get: () => 7, set() {}, configurable: true });
    const end = Date.now() + 100_000;
    while (Date.now() < end && !(looks.every((l) => p.map.lookStats()?.drawn.includes(l)) && !p.view.vegPending && !p.view.vegetation?.placing)) await sleep(100);
    await sleep(wait * 1000);
    p.view.renderNow();
    // The renderer does not say when a shader has a fault: its object is then missing from the picture without a word.
    const gl = p.view.renderer.getContext();
    const faults = p.view.renderer.info.programs.filter((x) => !gl.getProgramParameter(x.program, gl.LINK_STATUS)).map((x) => [x.name, gl.getProgramInfoLog(x.program), ...(gl.getAttachedShaders(x.program) ?? []).map((sh) => gl.getShaderInfoLog(sh))].filter(Boolean).join(' | ').slice(0, 800));
    return { faults, png: p.view.renderer.domElement.toDataURL('image/png'), facts: { drawn: p.map.lookStats()?.drawn, late: Date.now() >= end } };
  }, [want.toString(), Number(process.env.WAIT ?? 2)]);
  writeFileSync(`${out}/${name}.png`, Buffer.from(got.png.split(',')[1], 'base64'));
  if (got.facts.late) bad++;
  for (const f of got.faults) (bad++, console.log(name, 'SHADER FAULT', f));
  console.log(name, `${((Date.now() - t0) / 1000).toFixed(0)} s`, JSON.stringify(got.facts));
}
await browser.close();
process.exitCode = bad ? 1 : 0;
