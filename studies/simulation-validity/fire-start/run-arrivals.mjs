// The flat arrival test. node run-arrivals.mjs <today|rule|none> <out folder>   (the patch as in run-fires.mjs)
// Then: node run-arrivals.mjs table <out folder>
import { createServer } from 'vite';
import { readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const [rule, dir] = process.argv.slice(2);
if (rule === 'table') {
  const r = Object.fromEntries(['today', 'rule', 'none'].map((n) => [n, JSON.parse(readFileSync(join(dir, `arrivals-${n}.json`), 'utf8'))]));
  const min = (a) => (a === null ? 'later' : (a / 60).toFixed(1));
  console.log('| Fuel, ignition | Rule | 90 m | 300 m | 600 m | 1200 m | 2400 m | Cells burnt more than 1 % earlier than with no rule |\n|---|---|---|---|---|---|---|---|');
  for (const c of Object.keys(r.today)) for (const n of ['today', 'rule', 'none']) {
    const base = r.none[c].map;
    const early = r[n][c].map.filter((t, i) => t > 0 && (base[i] < 0 || t < 0.99 * base[i])).length;
    console.log(`| ${c} | ${n} | ${r[n][c].at.map(min).join(' | ')} | ${early} |`);
  }
  for (const n of ['today', 'rule', 'none']) console.log(n, 'run time (s):', Object.values(r[n]).reduce((a, x) => a + x.wallS, 0).toFixed(1));
} else {
  const root = fileURLToPath(new URL('../../../', import.meta.url));
  if (readFileSync(join(root, 'src/fire/spread/params.ts'), 'utf8').includes('grassRate') !== (rule === 'rule')) throw new Error(`the state of the patch does not fit "${rule}"`);
  const plugins = rule === 'none' ? [{ name: 'no-build-up', enforce: 'pre', transform: (code, id) => (/[\\/]spread[\\/]params\.ts$/.test(id.split('?')[0]) ? { code: code.replace('minBuild: 0.1,', 'minBuild: 1,'), map: null } : null) }] : [];
  const server = await createServer({ root, configFile: false, logLevel: 'error', appType: 'custom', server: { middlewareMode: true, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true, include: [] }, plugins });
  const { arrivals } = await server.ssrLoadModule('/studies/simulation-validity/fire-start/run-arrivals.ts');
  writeFileSync(join(dir, `arrivals-${rule}.json`), JSON.stringify(arrivals()));
  console.log(`ok arrivals ${rule}`);
  await server.close();
}
