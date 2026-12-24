// Builds record.ts with the repository's own bundler and runs it: node run.mjs OUT_DIR NAME...
import { spawnSync } from 'node:child_process';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const root = resolve(here, '..', '..', '..', '..');
const { build } = await import(resolve(root, 'node_modules', 'vite', 'dist', 'node', 'index.js'));
const outDir = mkdtempSync(join(tmpdir(), 'fs-record-'));
await build({
  root,
  configFile: false,
  publicDir: false,
  logLevel: 'warn',
  build: {
    ssr: true,
    outDir,
    emptyOutDir: true,
    target: 'node22',
    minify: false,
    reportCompressedSize: false,
    rollupOptions: { input: { record: join(here, 'record.ts') }, output: { format: 'es', entryFileNames: '[name].mjs', chunkFileNames: '[name]-[hash].mjs' } },
  },
});
const r = spawnSync(process.execPath, ['--max-old-space-size=1536', join(outDir, 'record.mjs'), ...process.argv.slice(2)], { stdio: 'inherit', cwd: root });
rmSync(outDir, { recursive: true, force: true });
process.exit(r.status ?? 1);
