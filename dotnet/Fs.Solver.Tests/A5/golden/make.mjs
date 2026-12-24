// Writes ../p3.json.gz: the TypeScript's answers to generated inputs, for the functions of areas A5 and A6 (lane p3).
// Run from the repository root with Node 22:  node dotnet/Fs.Solver.Tests/A5/golden/make.mjs
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { gzipSync } from 'node:zlib';
import { build } from 'vite';

const here = dirname(fileURLToPath(import.meta.url));
const out = mkdtempSync(join(tmpdir(), 'p3-golden-'));
const stub = {
  name: 'fuelmap-stub',
  enforce: 'pre',
  resolveId(source, importer) {
    return source.endsWith('/fuel/fuelMap') && importer?.replaceAll('\\', '/').endsWith('/fire/spread/fuelCache.ts')
      ? resolve(here, 'fuelmap-stub.ts')
      : null;
  },
};
await build({
  configFile: false,
  logLevel: 'error',
  plugins: [stub],
  build: { ssr: resolve(here, 'entry.ts'), outDir: out, emptyOutDir: true, minify: false },
});
const { cases } = await import(pathToFileURL(join(out, 'entry.js')).href);
const json = JSON.stringify({ cases }, (_k, v) => {
  if (typeof v === 'number') {
    if (Number.isNaN(v)) return { $num: 'NaN' };
    if (v === Infinity) return { $num: 'Infinity' };
    if (v === -Infinity) return { $num: '-Infinity' };
    if (Object.is(v, -0)) return { $num: '-0' };
  }
  if (ArrayBuffer.isView(v)) return Array.from(v, (x) => (Number.isFinite(x) && !Object.is(x, -0) ? x : { $num: Object.is(x, -0) ? '-0' : String(x) }));
  return v;
});
writeFileSync(resolve(here, '..', 'p3.json.gz'), gzipSync(json, { level: 9 }));
rmSync(out, { recursive: true, force: true });
console.log(`${cases.length} cases, ${json.length} bytes of JSON`);
