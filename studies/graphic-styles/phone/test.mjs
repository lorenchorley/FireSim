// A small test page and pictures of single looks. It is not part of the page for the owner.
//   node phone/test.mjs                 writes phone-test.html: choose looks, view, day or night, quality
//   node phone/test.mjs P1 P5 ...       also takes pictures in shots/ (far, near; TIMES=3,9 NIGHT=1 Q=1 SCALE=0.5 VIEWS=far, WITH=P5,P1 looks that are always on too)
//   node phone/test.mjs all:P1,P5,P9    one picture with all of these
//   node phone/test.mjs cards [P17 ...]  the twenty (or these) as the page shows them, AT=3 another moment (list-phone.json), shots/card-P1.png ...
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { bundle } from './bundle.mjs';

const here = join(dirname(fileURLToPath(import.meta.url)), '..'), ids = process.argv.slice(2), env = process.env;
const html = `<!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>Test of the phone looks</title><style>body{background:#222;color:#eee;font:14px sans-serif;display:flex;gap:16px}canvas{width:360px;height:640px}label{display:block}</style><canvas id="c"></canvas><div id="m"></div><script>
${bundle(join(here, 'phone')).replace(/<\/script/g, '<\\/script')}
const all = [...(PHONE.FIRE ?? []), ...(PHONE.SMOKE ?? []), ...(PHONE.LAND ?? [])], scene = { view: 'far', night: 0, time: 0, on: {}, scale: 1 };
window.start = PHONE.makeEngine(document.getElementById('c'), PHONE.BASE, all, PHONE.TOGETHER).then((e) => { window.engine = e; return all.map((l) => l.id); });
if (!location.hash) start.then((ids) => {
  const m = document.getElementById('m'), put = (text, change, on) => { const l = document.createElement('label'), i = document.createElement('input'); i.type = 'checkbox'; i.checked = on; i.onchange = () => change(i.checked); l.append(i, ' ' + text); m.append(l); }, out = document.createElement('pre');
  put('near', (x) => { scene.view = x ? 'near' : 'far'; }); put('night', (x) => { scene.night = x ? 1 : 0; }); let q = 2; put('simple', (x) => { q = x ? 1 : 2; for (const k in scene.on) scene.on[k] = q; }); put('half size', (x) => { scene.scale = x ? 0.5 : 1; });
  for (const id of ids) put(id, (x) => { if (x) scene.on[id] = q; else delete scene.on[id]; }); const b = document.createElement('button'); b.textContent = 'Measure each'; m.append(b, out); let busy = false;
  b.onclick = async () => { busy = true; out.textContent = engine.name + '\\n'; for (const view of ['far', 'near']) for (const id of ids) { const r = await engine.measure({ ...scene, view, time: 5, on: { [id]: q } }); out.textContent += view + ' ' + id + ' ' + r.ms.toFixed(2) + ' ms (' + r.by + ')\\n'; } busy = false; };
  const t0 = performance.now(), loop = () => { if (!busy) { scene.time = (performance.now() - t0) / 1000; engine.draw(scene); } requestAnimationFrame(loop); }; loop();
});
</script>`;
writeFileSync(join(here, 'phone-test.html'), html); console.log('phone-test.html', Math.round(html.length / 1024), 'KB');
if (ids.length) {
  const { chromium } = createRequire(env.PLAYWRIGHT_FROM ? pathToFileURL(env.PLAYWRIGHT_FROM) : import.meta.url)('@playwright/test'), dir = join(here, 'shots'); mkdirSync(dir, { recursive: true });
  const browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] }), page = await browser.newPage(); page.on('pageerror', (e) => { console.log('ERROR', e.message); process.exitCode = 1; });
  await page.goto(`${pathToFileURL(join(here, 'phone-test.html'))}#shots`); const known = await page.evaluate(() => start), q = Number(env.Q ?? 2), more = Object.fromEntries((env.WITH ?? '').split(',').filter(Boolean).map((k) => [k, q]));
  const twice = (scene) => page.evaluate(async ([scene]) => { engine.draw(scene); await Promise.all([PHONE.smokeReady, engine.ready()]); engine.draw(scene); return document.getElementById('c').toDataURL('image/png'); }, [scene]);
  if (ids[0] === 'cards') { for (const s of JSON.parse(readFileSync(join(here, 'list-phone.json'), 'utf8')).sketches) if (!ids[1] || ids.includes(s.id)) writeFileSync(join(dir, `card-${s.id.replace(/^P(\d)$/, 'P0$1')}.png`), Buffer.from((await twice({ view: s.show.view, night: s.show.night, time: Number(env.AT ?? s.show.at), shift: s.show.shift, on: Object.fromEntries([...s.show.with, s.id].map((k) => [k, q])) })).split(',')[1], 'base64')); ids.length = 0; }
  if (ids.length) await twice({ view: 'near', night: 0, time: 5, on: Object.fromEntries(known.map((k) => [k, 2])) });      // the prepared pictures are read now
  for (const arg of ids.includes('each') ? known : ids) for (const view of (env.VIEWS ?? 'far,near').split(',')) for (const time of (env.TIMES ?? '3,11').split(',').map(Number)) {
    const set = arg.startsWith('all:') ? arg.slice(4).split(',') : arg === 'none' ? [] : [arg], on = { ...more, ...Object.fromEntries(set.map((k) => [k, q])) }, missing = Object.keys(on).filter((k) => !known.includes(k)); if (missing.length) { console.log(`${missing} not found`); process.exitCode = 1; continue; }
    const r = await page.evaluate(([scene]) => { engine.draw(scene); const g = engine.gl.getError(); return { url: document.getElementById('c').toDataURL('image/png'), broken: engine.broken, g }; }, [{ view, night: Number(env.NIGHT ?? 0), time, on, scale: Number(env.SCALE ?? 1) }]);
    const name = `${arg.startsWith('all:') ? 'all' : arg}-${view}-${time}${env.NIGHT === '1' ? '-night' : ''}.png`; writeFileSync(join(dir, name), Buffer.from(r.url.split(',')[1], 'base64')); if (r.g || Object.keys(r.broken).length) { process.exitCode = 1; console.log(name, 'FAILED', r.g, JSON.stringify(r.broken)); } else console.log(name, 'ok');
  }
  await browser.close();
}
