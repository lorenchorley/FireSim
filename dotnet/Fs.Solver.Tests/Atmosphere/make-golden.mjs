#!/usr/bin/env node
// node make-golden.mjs OUT : bundles make-golden.ts (vite, as ts-export does) and writes goldens/fast-tier.bin.gz to OUT.
import { fileURLToPath } from 'node:url';
import { join } from 'node:path';
import { rmSync } from 'node:fs';
import { resolve } from 'node:path';

const here = fileURLToPath(new URL('.', import.meta.url));
const root = fileURLToPath(new URL('../../../', import.meta.url));
const outDir = join(root, '.air-golden-build'); // inside the repository so that packages resolve; removed below
const { build } = await import('vite');
await build({
  root,
  configFile: false,
  publicDir: false,
  logLevel: 'warn',
  build: { ssr: true, outDir, emptyOutDir: true, target: 'node22', minify: false, rollupOptions: { input: join(here, 'make-golden.ts'), output: { entryFileNames: 'golden.mjs' } } },
});
process.env.GOLDEN_OUT = resolve(process.argv[2] ?? join(here, 'goldens', 'fast-tier.bin.gz'));
await import(join(outDir, 'golden.mjs'));
rmSync(outDir, { recursive: true, force: true });
