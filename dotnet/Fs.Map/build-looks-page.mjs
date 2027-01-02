// One page that shows and measures the looks with recorded values, to open in a browser on a computer with a graphics card.
//   node build-looks-page.mjs RUN_FOLDER OUT.html [TIME,TIME,...]      SITE: folder of public/demo with the photo of the ground (katoomba)
// RUN_FOLDER: init.bin and snap-SECONDS.bin (dotnet/ts-export makes them). The page is not committed: it holds a recorded run.
import { fileURLToPath } from 'node:url';
import { existsSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { gzipSync } from 'node:zlib';
import { build } from 'vite';

const here = fileURLToPath(new URL('.', import.meta.url));
const repo = fileURLToPath(new URL('../../', import.meta.url));
const [folder, out, times] = process.argv.slice(2);
if (!folder || !out) throw new Error('node build-looks-page.mjs RUN_FOLDER OUT.html [TIME,TIME,...]');

const pack = (file) => gzipSync(readFileSync(file)).toString('base64');
const all = readdirSync(folder).filter((f) => /^snap-\d+\.bin$/.test(f)).map((f) => Number(f.slice(5, -4))).sort((a, b) => a - b);
const want = times ? times.split(',').map(Number) : all.filter((_, i) => all.length - 1 - i < 6);
const site = process.env.SITE ?? 'katoomba';
const photo = `${repo}public/demo/${site}/`;
const run = {
  run: folder.split(/[\\/]/).filter(Boolean).pop(),
  init: pack(`${folder}/init.bin`),
  snaps: want.filter((t) => all.includes(t)).map((t) => ({ t, data: pack(`${folder}/snap-${t}.bin`) })),
  photo: existsSync(photo + 'imagery.jpg') ? { site, meta: JSON.parse(readFileSync(photo + 'imagery.json', 'utf8')), jpg: readFileSync(photo + 'imagery.jpg').toString('base64') } : null,
};
const { output } = await build({
  configFile: false,
  root: here + 'looks-page',
  publicDir: false,
  logLevel: 'warn',
  resolve: { alias: { '@': repo + 'src' } },
  define: { 'process.env.NODE_ENV': '"production"' },
  build: { write: false, target: 'es2022', chunkSizeWarningLimit: 6000, lib: { entry: here + 'looks-page/page.ts', formats: ['es'], fileName: () => 'page.js' } },
}).then((r) => (Array.isArray(r) ? r[0] : r));
const script = output.filter((o) => o.type === 'chunk').map((o) => o.code).join('\n').replace(/<\/script/g, '<\\/script');
const html = readFileSync(here + 'looks-page/page.html', 'utf8').replace('/*SCRIPT*/', () => `const __RUN__ = ${JSON.stringify(run)};\n${script}`);
writeFileSync(out, html);
console.log(`${out}: ${Math.round(html.length / 1024)} KB, recorded times ${run.snaps.map((s) => s.t).join(' ')} s of ${all.length} (${all[0]} to ${all[all.length - 1]})`);
