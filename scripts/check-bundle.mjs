#!/usr/bin/env node
/**
 * Bundle budget of the production (APK) build: run `npm run build:cap` first, then `npm run check:bundle`.
 *
 * Checks the `dist/` folder that Capacitor copies into the app (webDir) and prints the figures the budgets in
 * docs/ARCHITECTURE.md ("Performance budgets") are written against:
 *   - the only page is index.html (no style guide, 3-D dev harness or legend gallery: they are dev pages, never built),
 *   - no source maps (`--mode capacitor` leaves them out; they are ~12 MB),
 *   - JavaScript and CSS size (raw and gzipped; the WebView reads files from the APK uncompressed, so the raw figure is what
 *     is parsed, the gzipped one is what a web host would send),
 *   - the entry chunk (index-*.js: everything the first screen needs before it can show Setup),
 *   - the GeoTIFF decoders the app never reads and pako stay out (vite.config.ts leaves them out; see LEFT_OUT below),
 *   - the bundled data (public/demo, public/replays) stays what the manifest says.
 * The exit code is 1 when a budget is exceeded, or when there is nothing to measure it on.
 *
 *   npm run build:cap && node scripts/check-bundle.mjs [--dist dist]
 */
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';

const arg = (name, dflt) => {
  const i = process.argv.indexOf(`--${name}`);
  return i > 0 ? process.argv[i + 1] : dflt;
};
const dist = path.resolve(arg('dist', 'dist'));
if (!fs.existsSync(dist)) {
  console.error(`No ${dist}: run \`npm run build:cap\` first.`);
  process.exit(2);
}

/** Budgets (kB): a regression guard with ~10 % headroom over the measured size, not a target. Raise one only with a reason. */
const BUDGET = {
  entryGzipKb: 195, // index-*.js gzip: the main bundle (all screens, the Data sets screen and the model card text)
  jsGzipKb: 1060, // every chunk, gzip (the render chunk with three.js and the sim chunk are the big ones). 1000 until 0.8.0 (992.9 kB); the owner raised it to 1060 on 2026-11-08 (D37) for the desktop detail setting, the app's desktop link and the validity work: ask again before raising it further
  cssKb: 135, // raw (minified)
  cssGzipKb: 25,
  demoMb: 36, // public/demo (nine sites, 33.1 MiB since Mount Tomah was added on 2026-10-07; it was 31 for the first eight, 29.0 MiB)
};

/**
 * Code the build leaves out on purpose (vite.config.ts, `stubUnusedTiffCode`, 87 kB gzip): the GeoTIFF decoders the app never
 * reads (LERC and ZSTD carry WebAssembly as base64 text; JPEG; WebP) and pako (fast-png's fflate inflates instead). Each marker
 * is text only that code has. The stub's own message must be there too: if a geotiff update moves its files, the stub stops
 * matching, the decoders come back, and this fails.
 */
const LEFT_OUT = [
  { what: 'the LERC and ZSTD decoders (WebAssembly text)', marker: 'AGFzbQEAAAAB' },
  { what: 'the GeoTIFF JPEG decoder', marker: 'buildHuffmanTable: codeLength mismatch' },
  { what: 'the GeoTIFF WebP decoder', marker: 'Cannot decode WebImage' },
  { what: 'pako', marker: 'incorrect header check' },
];
const STUB_MARKER = 'This build has no decoder for this TIFF compression';

const walk = (d) => fs.readdirSync(d, { withFileTypes: true }).flatMap((e) => (e.isDirectory() ? walk(path.join(d, e.name)) : [path.join(d, e.name)]));
const files = walk(dist);
const rel = (f) => path.relative(dist, f).split(path.sep).join('/');
const kb = (n) => n / 1024;
const gz = (f) => zlib.gzipSync(fs.readFileSync(f), { level: 9 }).length;

const problems = [];
const pages = files.filter((f) => f.endsWith('.html')).map(rel);
if (pages.length !== 1 || pages[0] !== 'index.html') problems.push(`expected index.html as the only page, found: ${pages.join(', ') || 'none'}`);
const maps = files.filter((f) => f.endsWith('.map'));
if (maps.length) problems.push(`${maps.length} source map(s) in the app bundle (build with --mode capacitor)`);

const assets = files.filter((f) => rel(f).startsWith('assets/') && !f.endsWith('.map'));
const js = assets.filter((f) => f.endsWith('.js'));
const css = assets.filter((f) => f.endsWith('.css'));
const sum = (list, fn) => list.reduce((a, f) => a + fn(f), 0);
const size = (f) => fs.statSync(f).size;
const entry = js.find((f) => /^assets\/index-[\w-]+\.js$/.test(rel(f))); // (`rel`: a path of this computer has backslashes on Windows)
const demo = files.filter((f) => rel(f).startsWith('demo/'));
const fig = {
  jsKb: kb(sum(js, size)),
  jsGzipKb: kb(sum(js, gz)),
  entryKb: entry ? kb(size(entry)) : NaN,
  entryGzipKb: entry ? kb(gz(entry)) : NaN,
  cssKb: kb(sum(css, size)),
  cssGzipKb: kb(sum(css, gz)),
  demoMb: sum(demo, size) / 1048576,
};
const check = (name, value, limit) => {
  // No file found gives NaN or 0: that is no measurement, and it must not pass as a small one.
  if (!(value > 0)) {
    console.log(`NONE ${name.padEnd(14)} ${'?'.padStart(8)}  (budget ${limit})`);
    problems.push(`${name} was not measured: no such file in the bundle`);
    return;
  }
  const ok = value <= limit;
  console.log(`${ok ? 'ok  ' : 'OVER'} ${name.padEnd(14)} ${value.toFixed(1).padStart(8)}  (budget ${limit})`);
  if (!ok) problems.push(`${name} ${value.toFixed(1)} is over the budget of ${limit}`);
};
console.log(`${dist}: ${files.length} files, ${js.length} scripts, ${css.length} stylesheet(s), page(s): ${pages.join(', ')}`);
check('entry gzip kB', fig.entryGzipKb, BUDGET.entryGzipKb);
check('js gzip kB', fig.jsGzipKb, BUDGET.jsGzipKb);
check('css kB', fig.cssKb, BUDGET.cssKb);
check('css gzip kB', fig.cssGzipKb, BUDGET.cssGzipKb);
check('demo data MB', fig.demoMb, BUDGET.demoMb);
console.log(`     (raw: js ${fig.jsKb.toFixed(0)} kB, entry ${entry ? `${fig.entryKb.toFixed(0)} kB` : 'not found'})`);
const scripts = js.map((f) => ({ name: rel(f), text: fs.readFileSync(f, 'utf8') }));
const back = LEFT_OUT.flatMap(({ what, marker }) => scripts.filter((s) => s.text.includes(marker)).map((s) => `${what} is back in the bundle (${s.name})`));
if (!scripts.some((s) => s.text.includes(STUB_MARKER))) back.push('the stub for the unused GeoTIFF decoders is not in the bundle: vite.config.ts no longer matches geotiff');
console.log(`${back.length ? 'OVER' : 'ok  '} ${'left out'.padEnd(14)} ${back.length ? `${back.length} problem(s)` : `none of ${LEFT_OUT.length} found`}`);
problems.push(...back);
for (const p of problems) console.error(`FAIL ${p}`);
process.exit(problems.length ? 1 : 0);
