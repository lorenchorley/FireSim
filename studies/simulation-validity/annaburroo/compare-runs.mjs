// Level 2 of METHOD.md: whole runs on a flat plot.
//   node studies/simulation-validity/annaburroo/compare-runs.mjs run <set> <out folder>   one set of runs, writes <out folder>/<set>.csv
//   node studies/simulation-validity/annaburroo/compare-runs.mjs trial                    one run with invented inputs, for its cost
// Sets: main, cell20, cell30, nobuild, ownload. Run one set in one process.
import { createServer } from 'vite';
import { writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { readFires } from './stats.mjs';

const [mode, set, outDir] = process.argv.slice(2);
const SETS = { main: { cell: 10 }, cell20: { cell: 20 }, cell30: { cell: 30 }, nobuild: { cell: 10, noBuild: true }, ownload: { cell: 10, ownLoad: true } };
const cfg = mode === 'trial' ? SETS.main : SETS[set];
if (!cfg || (mode === 'run' && !outDir)) throw new Error('usage: compare-runs.mjs run <set> <out folder> | trial');

/** Diagnostic only: takes the slow start of new fires out, in this process, without a change in src/. */
const noBuildPatch = {
  name: 'study-no-build-up',
  enforce: 'pre',
  transform(code, id) {
    if (!/[\\/]src[\\/]fire[\\/]spread[\\/]params\.ts$/.test(id.split('?')[0])) return null;
    if (!code.includes('minBuild: 0.1,')) throw new Error('params.ts no longer contains "minBuild: 0.1,": update the patch');
    return { code: code.replace('minBuild: 0.1,', 'minBuild: 1,'), map: null };
  },
};
const root = fileURLToPath(new URL('../../../', import.meta.url));
const server = await createServer({
  root, configFile: false, logLevel: 'error', appType: 'custom', server: { middlewareMode: true, hmr: false, watch: null },
  optimizeDeps: { noDiscovery: true, include: [] }, plugins: cfg.noBuild ? [noBuildPatch] : [],
});
const { runFlat } = await server.ssrLoadModule('/studies/simulation-validity/annaburroo/run-flat.ts');

/** The load that gives the wanted grass state (METHOD.md section 6), or the measured load. 6.01 and 3.01: 6 or 3 split over two layers rounds to just under it. */
const load = (f) => {
  const t = f.load_kgm2 * 10;
  if (cfg.ownLoad) return t;
  return f.state === 'natural' ? Math.max(t, 6.01) : Math.min(Math.max(t, 3.01), 5.9);
};
if (mode === 'trial') {
  console.log(runFlat({ fire: 'invented', cell: 10, windMs: 5, moisture: 7, curing: 95, loadTha: 4, tempC: 30, rh: 30, lineM: 80, tEndS: 200 }));
} else {
  const rows = [];
  for (const f of readFires()) {
    const o = runFlat({ fire: f.fire, cell: cfg.cell, windMs: f.wind10_ms, moisture: f.moisture_pct, curing: f.curing_pct, loadTha: load(f), tempC: f.temp_c, rh: f.rh_pct, lineM: f.line_m, tEndS: f.t_end_s });
    if (!cfg.ownLoad && o.state !== f.state) throw new Error(`${f.fire}: state ${o.state}, wanted ${f.state}`);
    rows.push(o);
    if (rows.length % 10 === 0) console.log(`${set} ${rows.length}, last ${o.wallS.toFixed(1)} s`);
  }
  writeFileSync(join(outDir, `${set}.csv`), `fire,state,advance_m,mean_ms,late_ms,run_wind_ms\n${rows.map((o) => [o.fire, o.state, o.advanceM.toFixed(1), o.meanMs.toFixed(4), o.lateMs.toFixed(4), o.windMs.toFixed(3)].join(',')).join('\n')}\n`);
  console.log(`ok ${set} ${rows.length} fires`);
}
await server.close();
