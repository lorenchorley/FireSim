#!/usr/bin/env node
// node dotnet/ts-export/replay/run.mjs FRAMES_DIR OUT_DIR [embers=off] : the TypeScript solver on the recorded messages, under Node (OUT_DIR/node) and in Chromium (OUT_DIR/chromium).
// node dotnet/ts-export/replay/run.mjs diff FRAMES_A FRAMES_B : what the two sets of messages ask, value by value.
import { spawnSync } from 'node:child_process';
import { mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { build } from 'vite';
import { chromium } from '@playwright/test';

const here = dirname(fileURLToPath(import.meta.url));
const root = resolve(here, '../../..');
const diff = process.argv[2] === 'diff';
const embers = !process.argv.includes('embers=off');
const [from, to] = process.argv.slice(diff ? 3 : 2, diff ? 5 : 4).map((p) => resolve(p));
const out = join(root, 'dotnet/fixtures/.build-replay');
const bundle = (dir, extra) => build({ root, configFile: false, publicDir: false, logLevel: 'warn', build: { outDir: join(out, dir), emptyOutDir: true, minify: false, target: 'es2022', reportCompressedSize: false, ...extra } });

if (diff) {
  await bundle('diff', { ssr: join(here, 'diff.ts'), rollupOptions: { output: { format: 'es', entryFileNames: 'diff.mjs', codeSplitting: false } } });
  process.exit(spawnSync(process.execPath, [join(out, 'diff/diff.mjs'), from, to], { stdio: 'inherit' }).status ?? 1);
}

await bundle('node', { ssr: join(here, 'node.ts'), rollupOptions: { output: { format: 'es', entryFileNames: 'node.mjs', codeSplitting: false } } });
await bundle('page', { lib: { entry: join(here, 'page.ts'), formats: ['iife'], name: 'replayPage', fileName: () => 'page.js' } });

const node = spawnSync(process.execPath, [join(out, 'node/node.mjs'), from, join(to, 'node'), ...(embers ? [] : ['embers=off'])], { stdio: 'inherit' });
if (node.status !== 0) process.exit(node.status ?? 1);

const browser = await chromium.launch();
const page = await browser.newPage();
await page.addScriptTag({ path: join(out, 'page/page.js') });
const frames = readdirSync(from).filter((f) => f.endsWith('.bin')).sort().map((f) => readFileSync(join(from, f)).toString('base64'));
const figures = await page.evaluate(([f, e]) => window.replayFrames(f, e), [frames, embers]);
mkdirSync(join(to, 'chromium'), { recursive: true });
for (const f of figures) {
  writeFileSync(join(to, 'chromium', `arrival-${f.t}.f32`), Buffer.from(f.arrival, 'base64'));
  delete f.arrival;
}
writeFileSync(join(to, 'chromium', 'figures.json'), JSON.stringify(figures, null, 1));
console.log(`node ${process.version}, chromium ${browser.version()}`);
console.log(JSON.stringify(figures));
await browser.close();
