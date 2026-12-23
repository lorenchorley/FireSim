// Loads one TypeScript module of this study (and, through it, src/ exactly as it is) with the repository's own Vite, in Node.
//
//   node studies/cliff-effect/scripts/launch.mjs <module.ts> [arguments passed to its default export]
//
// One text patch, seen only by this process: `buildScenario` keeps the arguments it gives to `buildFuelMap` in a global, so
// that a treatment can build the fuel map again from the same inputs with a different cliff rule. Nothing in src/ is changed.
import { createServer } from 'vite';
import { resolve, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const root = resolve(here, '../../..');
const [module, ...args] = process.argv.slice(2);
if (!module) throw new Error('usage: launch.mjs <module.ts> [args]');

const keepFuelArguments = {
  name: 'study-keep-fuel-arguments',
  enforce: 'pre',
  transform(code, id) {
    if (!/[\\/]src[\\/]scenario[\\/]build\.ts$/.test(id.split('?')[0])) return null;
    const from = 'const fuel = buildFuelMap({';
    if (!code.includes(from)) throw new Error(`build.ts no longer contains "${from}": update the patch`);
    return { code: code.replace(from, 'const fuel = buildFuelMap((globalThis as any).__cliffStudyFuelArgs = {'), map: null };
  },
};

const server = await createServer({
  root,
  configFile: false,
  logLevel: 'error',
  appType: 'custom',
  server: { middlewareMode: true, hmr: false, ws: false, watch: null },
  optimizeDeps: { noDiscovery: true, include: [] },
  resolve: { alias: { '@': resolve(root, 'src') } },
  plugins: [keepFuelArguments],
});
let code = 0;
try {
  const mod = await server.ssrLoadModule(`/studies/cliff-effect/scripts/${module}`);
  await mod.default(...args);
} catch (e) {
  console.error(e && e.stack ? e.stack : e);
  code = 1;
} finally {
  await server.close();
}
process.exit(code);
