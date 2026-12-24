// Builds make-goldens.ts with the repository's bundler (as dotnet/ts-export/run.mjs does) and runs it.
//   node dotnet/Fs.Scenario.Tests/Parity/make-goldens.mjs OUT_DIR
// OUT_DIR gets goldens.json (copy it beside this file to update the test), each start message and the canonical text of its parts.
import { spawnSync } from 'node:child_process';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { build } from 'vite';

const here = dirname(fileURLToPath(import.meta.url));
const root = resolve(here, '..', '..', '..');
const out = resolve(process.argv[2] ?? join(here, 'out'));
// Inside the repository so that node finds its packages (git ignores fixtures/).
const buildDir = join(root, 'dotnet', 'fixtures', '.build-scenario-goldens');
await build({
  root,
  configFile: false,
  publicDir: false,
  logLevel: 'warn',
  build: { ssr: true, outDir: buildDir, emptyOutDir: true, target: 'node22', minify: false, reportCompressedSize: false, rollupOptions: { input: { goldens: 'dotnet/Fs.Scenario.Tests/Parity/make-goldens.ts' }, output: { format: 'es', entryFileNames: '[name].mjs' } } },
});
const r = spawnSync(process.execPath, ['--max-old-space-size=2048', join(buildDir, 'goldens.mjs'), out], { stdio: 'inherit', cwd: root, env: { ...process.env, FS_REPO_ROOT: root } });
process.exit(r.status ?? 1);
