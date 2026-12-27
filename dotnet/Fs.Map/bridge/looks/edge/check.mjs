// The drawn edge of the fire, checked in real pictures (the container's browser draws in software). From dotnet/Fs.Map:
//   node build-looks-page.mjs RUN_FOLDER PAGE.html
//   node bridge/looks/edge/check.mjs PAGE.html OUT_FOLDER
// 1. The whole air is filled with thick smoke: the active line must still differ clearly from the picture beside it.
// 2. A coloured layer is shown: farther than two points from the line no pixel may change.
// Exit code 1 when one of them does not hold.
import { mkdirSync, writeFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import { chromium } from '@playwright/test';

const [page0, out] = process.argv.slice(2);
mkdirSync(out, { recursive: true });
/** Least distance between the line and what is beside it: the root of the squared differences of red, green and blue (0 to 255). */
const CLEAR = 60;
const browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
let bad = 0;
const say = (ok, text) => {
  if (!ok) bad++;
  console.log(ok ? 'ok    ' : 'FAILED', text);
};

async function open(hash) {
  const page = await browser.newPage({ viewport: { width: 640, height: 360 } });
  page.on('pageerror', (e) => say(false, e.message));
  page.on('console', (m) => m.type() === 'error' && say(false, m.text().slice(0, 1500)));
  await page.goto(`${pathToFileURL(page0).href}#bar=0&embers=0&${hash}`);
  await page.waitForFunction(() => { const s = window.__looksPage?.map.lookStats(); return s && s.drawn.length > 0 && s.drawn.length === s.on.length; }, null, { timeout: 180_000 });
  return page;
}

/** The picture, and the picture of the line alone. Drawn out of turn: the look's own picture belongs to the same frame. */
const read = (page) => page.evaluate(() => {
  const { view } = window.__looksPage;
  const r = view.renderer;
  // Always the same moment: what moves by itself (flicker, decoration) then stands in one place in every picture.
  const real = performance.now;
  performance.now = () => 1e6;
  try {
    view.renderNow();
    // No time passes until the next picture, so this clock of the flicker stays as it is set here.
    view.u.uClock.value = 1000;
    view.renderNow();
  } finally {
    performance.now = real;
  }
  const gl = r.getContext();
  const w = gl.drawingBufferWidth, h = gl.drawingBufferHeight;
  const shown = new Uint8Array(w * h * 4);
  gl.readPixels(0, 0, w, h, gl.RGBA, gl.UNSIGNED_BYTE, shown);
  const look = window.__firesimLooks.looks.find((l) => l.ids.includes('k1'));
  const line = new Uint8Array(w * h * 4);
  if (look.compose.uniforms.uK1On.value && look.target.width === w) r.readRenderTargetPixels(look.target, 0, 0, w, h, line);
  return { w, h, shown: [...shown], line: [...line], png: r.domElement.toDataURL('image/png') };
}); // prettier-ignore
const save = (name, png) => writeFileSync(`${out}/${name}.png`, Buffer.from(png.split(',')[1], 'base64'));

{
  const page = await open('looks=g4,g9,k1&view=inside');
  await page.evaluate(async () => {
    const { view } = window.__looksPage;
    const air = view.snap.atmosphere;
    view.update({ ...view.snap, atmosphere: { ...air, smoke: air.smoke.map(() => 4e-3) } });
    for (let i = 0; i < 12; i++) { view.renderNow(); await new Promise((d) => setTimeout(d, 200)); }
  }); // prettier-ignore
  const { w, h, shown, line, png } = await read(page);
  save('full-smoke', png);
  const differences = [];
  for (let y = 12; y < h - 12; y++) {
    for (let x = 12; x < w - 12; x++) {
      const o = (y * w + x) * 4;
      if (line[o] < 230) continue;
      // The nearest places round it that neither the line nor its glow reaches.
      const beside = [];
      for (const [dx, dy] of [[12, 0], [-12, 0], [0, 12], [0, -12], [9, 9], [-9, 9], [9, -9], [-9, -9]]) {
        const p = ((y + dy) * w + x + dx) * 4;
        if (line[p] + line[p + 1] + line[p + 2] === 0) beside.push(Math.hypot(shown[p] - shown[o], shown[p + 1] - shown[o + 1], shown[p + 2] - shown[o + 2]));
      }
      if (beside.length) differences.push(Math.min(...beside));
    }
  }
  differences.sort((a, b) => a - b);
  const low = differences[Math.floor(differences.length * 0.05)] ?? 0;
  say(differences.length > 100 && low >= CLEAR, `behind full smoke: ${differences.length} pixels of the line; 95 % of them differ by ${low.toFixed(0)} or more from the picture beside them (at least ${CLEAR})`);
  await page.close();
}
{
  // J12 leaves ground and layers as they are and is on in both, so the same drawing is compared. Alone it would go straight to the
  // screen, without the full-screen pass (`plain`), and a few values would then be rounded another way: both go through the pass here.
  const page = await open('looks=j12,k1&view=wide&overlay=slope&trees=0');
  await page.evaluate(() => { window.__firesimLooks.looks.find((l) => l.ids.includes('j12')).plain = false; }); // prettier-ignore
  const draw = async (looks) => {
    await page.evaluate((ids) => window.__looksPage.map.setLooks(ids), looks);
    await page.waitForFunction((n) => window.__looksPage.map.lookStats().drawn.length === n, looks.length, { timeout: 60_000 });
    await page.evaluate(async () => { for (let i = 0; i < 5; i++) { window.__looksPage.view.renderNow(); await new Promise((d) => setTimeout(d, 100)); } }); // prettier-ignore
    return read(page);
  };
  await page.evaluate(() => window.__looksPage.map.setLayers({ flames: false, smoke: false }));
  const before = await draw(['j12']);
  const withLine = await draw(['j12', 'k1']);
  save('layer', withLine.png);
  const without = await draw(['j12']);
  save('layer-without', without.png);
  const moved = without.shown.filter((v, i) => v !== before.shown[i]).length;
  say(moved === 0, `without the line before and after: ${moved} values differ`);
  let onLine = 0;
  let changed = 0;
  let most = 0;
  const box = [1e9, 1e9, -1, -1];
  for (let i = 0; i < withLine.shown.length; i += 4) {
    const drawn = withLine.line[i] + withLine.line[i + 2] > 0;
    if (drawn) onLine++;
    else {
      const by = Math.max(...[0, 1, 2].map((c) => Math.abs(withLine.shown[i + c] - without.shown[i + c])));
      if (by === 0) continue;
      const x = (i / 4) % withLine.w;
      const y = Math.floor(i / 4 / withLine.w);
      changed++;
      most = Math.max(most, by);
      box.splice(0, 4, Math.min(box[0], x), Math.min(box[1], y), Math.max(box[2], x), Math.max(box[3], y));
    }
  }
  say(onLine > 20 && changed === 0, `coloured layer: ${onLine} pixels of the line, ${changed} other pixels changed${changed ? `, by ${most} at most, in x ${box[0]} to ${box[2]}, y ${box[1]} to ${box[3]}` : ''}`);
  await page.close();
}
await browser.close();
process.exitCode = bad ? 1 : 0;
