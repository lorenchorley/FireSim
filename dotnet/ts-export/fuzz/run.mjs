#!/usr/bin/env node
/**
 * Writes the random stress cases of src/sim/validation/fuzzCases.ts as files that C# reads (Fs.Solver.Tests, HeadFireStopTests):
 *   node dotnet/ts-export/fuzz/run.mjs OUT FROM COUNT [fast|standard]     OUT/SEED.bin.gz (the "init" message) and OUT/SEED.json
 * Node 22, node_modules in the repository root. It reads the application's code and never changes it.
 */
import { spawnSync } from 'node:child_process';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { build } from 'vite';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
if (process.argv.length < 5) throw new Error('usage: run.mjs OUT FROM COUNT [fast|standard]');
const outDir = mkdtempSync(join(tmpdir(), 'fuzz-export-'));
try {
  await build({
    root,
    configFile: false,
    publicDir: false,
    logLevel: 'warn',
    build: { ssr: true, outDir, emptyOutDir: true, target: 'node22', minify: false, rollupOptions: { input: { cases: 'dotnet/ts-export/fuzz/cases.ts' }, output: { format: 'es', entryFileNames: '[name].mjs' } } },
  });
  const r = spawnSync(process.execPath, [join(outDir, 'cases.mjs'), ...process.argv.slice(2)], { stdio: 'inherit', cwd: root });
  process.exitCode = r.status ?? 1;
} finally {
  rmSync(outDir, { recursive: true, force: true });
}
