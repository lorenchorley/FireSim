// Bundles src/render and the canvas helpers of src/ui behind bridge/bridge.ts, with the repository's own Vite.
// Writes wwwroot/dist (git-ignored). Changes nothing in src/ or package.json.
import { fileURLToPath } from 'node:url';
import { rm } from 'node:fs/promises';
import { build } from 'vite';

const here = fileURLToPath(new URL('.', import.meta.url));
const repo = fileURLToPath(new URL('../../', import.meta.url));

await rm(here + 'wwwroot/dist', { recursive: true, force: true });
await build({
  configFile: false,
  root: here + 'bridge',
  publicDir: false,
  logLevel: 'warn',
  resolve: { alias: { '@': repo + 'src' } },
  define: { 'process.env.NODE_ENV': '"production"' },
  build: {
    outDir: here + 'wwwroot/dist',
    emptyOutDir: true,
    target: 'es2022',
    sourcemap: false,
    chunkSizeWarningLimit: 4000,
    lib: { entry: here + 'bridge/bridge.ts', formats: ['es'], fileName: () => 'bridge.js' },
  },
});
