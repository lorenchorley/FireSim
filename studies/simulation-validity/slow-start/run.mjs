// How much time does the slow start of a new fire cost, and is it ever made up?
//   node studies/simulation-validity/slow-start/run.mjs [OUT.csv]        from the repository root; about a minute
// One point fire on flat ground, as built and with the slow start taken out. Taking it out is a change in this launcher only:
// `build.minBuild` of src/fire/spread/params.ts becomes 1, so every fire has its full speed at once. Nothing in src/ changes.
import { writeFileSync } from 'node:fs';
import { createServer } from 'vite';

const DISTANCES = [300, 600, 1200, 2400, 4800];
const START = -4000;
const HOURS = 4;
const lines = ['fuel,slow_start,distance_m,arrival_min'];
for (const slowStart of [true, false]) {
  const patch = {
    name: 'no-slow-start',
    enforce: 'pre',
    transform(code, id) {
      if (!/spread[\\/]params\.ts$/.test(id.split('?')[0])) return null;
      if (code.split('minBuild: 0.1,').length !== 2) throw new Error('slow-start: minBuild is no longer where it was in params.ts');
      return { code: code.replace('minBuild: 0.1,', 'minBuild: 1,'), map: null };
    },
  };
  const server = await createServer({
    configFile: false, logLevel: 'error', appType: 'custom', plugins: slowStart ? [] : [patch],
    server: { middlewareMode: true, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true, include: [] },
  });
  const { synth, runSim } = await server.ssrLoadModule('/src/sim/validation/harness.ts');
  const { FuelType } = await server.ssrLoadModule('/src/core/types.ts');
  for (const fuel of ['Grassland', 'DryForestShrubby']) {
    const scenario = synth({
      extent: 9000, cellSize: 30, windKmh: 30, windFromDeg: 270, elevation: () => 50, duration: HOURS * 3600, fuelType: FuelType[fuel], options: { embers: false },
      ignitions: [{ id: 'p', kind: 'point', points: [[START, 0]], time: 0, radius: 60, origin: 'observed' }],
    });
    const run = runSim(scenario, { until: HOURS * 3600, moisturePct: 6, keepSnaps: false });
    const arrival = run.sim.snapshot().fire.arrivalTime;
    const g = scenario.terrain.grid;
    const row = Math.round(-g.y0 / g.cellSize) * g.nx;
    for (const d of DISTANCES) {
      const t = arrival[row + Math.round((START + d - g.x0) / g.cellSize)];
      lines.push([fuel, slowStart ? 'yes' : 'no', d, Number.isFinite(t) ? (t / 60).toFixed(1) : ''].join(','));
    }
  }
  await server.close();
}
const text = `${lines.join('\n')}\n`;
if (process.argv[2]) writeFileSync(process.argv[2], text);
console.log(text);
process.exit(0);
