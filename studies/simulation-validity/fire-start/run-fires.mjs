// Whole runs on a flat plot (METHOD.md section 3), with the run of ../annaburroo/run-flat.ts.
//   node studies/simulation-validity/fire-start/run-fires.mjs <line|point> <cell in m> <today|rule|none> <out folder>
// "rule" needs fire-start-rule.patch applied to the working copy; "today" and "none" need it not applied. "none" takes the slow start out.
import { createServer } from 'vite';
import { readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { readFires } from '../annaburroo/stats.mjs';

const [kind, cell, rule, outDir] = process.argv.slice(2);
if (!outDir || !['line', 'point'].includes(kind) || !['today', 'rule', 'none'].includes(rule)) throw new Error('usage: run-fires.mjs <line|point> <cell> <today|rule|none> <out folder>');
const root = fileURLToPath(new URL('../../../', import.meta.url));
const patched = readFileSync(join(root, 'src/fire/spread/params.ts'), 'utf8').includes('grassRate');
if (patched !== (rule === 'rule')) throw new Error(`the patch is ${patched ? '' : 'not '}applied, which does not fit "${rule}"`);
export const noBuild = {
  name: 'study-no-build-up',
  enforce: 'pre',
  transform(code, id) {
    if (!/[\\/]src[\\/]fire[\\/]spread[\\/]params\.ts$/.test(id.split('?')[0])) return null;
    if (!code.includes('minBuild: 0.1,')) throw new Error('params.ts no longer contains "minBuild: 0.1,": update the patch');
    return { code: code.replace('minBuild: 0.1,', 'minBuild: 1,'), map: null };
  },
};
const server = await createServer({
  root, configFile: false, logLevel: 'error', appType: 'custom', server: { middlewareMode: true, hmr: false, watch: null },
  optimizeDeps: { noDiscovery: true, include: [] }, plugins: rule === 'none' ? [noBuild] : [],
});
const { runFlat } = await server.ssrLoadModule('/studies/simulation-validity/annaburroo/run-flat.ts');
/** The load that gives the wanted grass state, as in ../annaburroo/compare-runs.mjs. */
const load = (f) => (f.state === 'natural' ? Math.max(f.load_kgm2 * 10, 6.01) : Math.min(Math.max(f.load_kgm2 * 10, 3.01), 5.9));
const rows = [];
let wall = 0;
for (const f of kind === 'line' ? readFires() : readFires(new URL('./point-fires.csv', import.meta.url))) {
  const o = runFlat({ fire: f.fire, cell: Number(cell), windMs: f.wind10_ms, moisture: f.moisture_pct, curing: f.curing_pct, loadTha: load(f), tempC: f.temp_c, rh: f.rh_pct, lineM: f.line_m, tEndS: f.t_end_s });
  if (o.state !== f.state) throw new Error(`${f.fire}: state ${o.state}, wanted ${f.state}`);
  wall += o.wallS;
  rows.push([f.fire, o.advanceM.toFixed(1), o.meanMs.toFixed(4), (f.d_end_m / f.t_end_s).toFixed(4)].join(','));
}
writeFileSync(join(outDir, `${kind}-${cell}-${rule}.csv`), `fire,advance_m,run_ms,measured_ms\n${rows.join('\n')}\n`);
console.log(`ok ${kind} ${cell} ${rule}: ${rows.length} fires, ${wall.toFixed(1)} s of run time`);
await server.close();
