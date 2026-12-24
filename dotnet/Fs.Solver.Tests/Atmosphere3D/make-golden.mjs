#!/usr/bin/env node
// node make-golden.mjs OUT [SCRIPT] : bundles SCRIPT (make-golden.ts; vite, as ts-export does) and writes its hashes to OUT.
import { rmSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = fileURLToPath(new URL('.', import.meta.url));
const root = fileURLToPath(new URL('../../../', import.meta.url));
const script = process.argv[3] ?? 'make-golden.ts';
const outDir = join(root, '.air3d-golden-build'); // inside the repository so that packages resolve; removed below
const { build } = await import('vite');
await build({
  root,
  configFile: false,
  publicDir: false,
  logLevel: 'warn',
  build: { ssr: true, outDir, emptyOutDir: true, target: 'node22', minify: false, rollupOptions: { input: join(here, script), output: { entryFileNames: 'golden.mjs' } } },
});
process.env.GOLDEN_OUT = resolve(process.argv[2] ?? join(here, 'goldens', 'air-run.json'));
process.env.FS_REPO_ROOT = root;
await import(join(outDir, 'golden.mjs'));
rmSync(outDir, { recursive: true, force: true });
