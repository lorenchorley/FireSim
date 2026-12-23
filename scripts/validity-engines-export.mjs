#!/usr/bin/env node
/**
 * Prepares the cross-engine check (plan 15d idea 19; e2e/validity-engines.spec.ts): for each golden scenario (src/sim/validation/golden/specs.ts)
 * builds the scenario in Node, writes it as JSON plus one binary blob (a browser page rebuilds it from them), and runs it here with the real
 * `Simulation` to record what Node gives at each golden mark: the snapshot hash (the same code the page runs), the part hashes, the burnt area and
 * the final arrival-time raster.
 *
 *   node scripts/validity-engines-export.mjs <outdir> [golden id]
 *
 * Writes <outdir>/<id>.json, <outdir>/<id>.bin and <outdir>/index.json. Takes about a minute (the Standard tier is the slow one).
 */
import { createServer } from 'vite';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const outDir = process.argv[2];
const only = process.argv[3] ?? null; // a golden id: export just that one (a quick try)
if (!outDir) throw new Error('usage: validity-engines-export.mjs <outdir>');
mkdirSync(outDir, { recursive: true });

const server = await createServer({
  root,
  configFile: false,
  logLevel: 'error',
  appType: 'custom',
  server: { middlewareMode: true, hmr: false, watch: null },
  optimizeDeps: { noDiscovery: true, include: [] },
  resolve: { alias: { '@': resolve(root, 'src') } },
});
const index = [];
try {
  const { GOLDEN_SPECS } = await server.ssrLoadModule('/src/sim/validation/golden/specs.ts');
  const { GOLDEN_HASH_SKIP } = await server.ssrLoadModule('/src/sim/validation/golden/run.ts');
  const { serializeScenario, pageHasher } = await server.ssrLoadModule('/src/sim/validation/golden/engines.ts');
  const { Simulation } = await server.ssrLoadModule('/src/sim/simulation.ts');
  const hasher = pageHasher();
  for (const spec of GOLDEN_SPECS.filter((x) => !only || x.id === only)) {
    const c0 = Date.now();
    const scenario = await spec.build();
    const { json, blob } = serializeScenario(scenario);
    writeFileSync(resolve(outDir, `${spec.id}.json`), JSON.stringify(json));
    writeFileSync(resolve(outDir, `${spec.id}.bin`), blob);
    const marks = new Set(spec.marks);
    const at = {};
    let final = null;
    const b64 = (a) => (a ? Buffer.from(a.buffer, a.byteOffset, a.byteLength).toString('base64') : null);
    const last = spec.marks[spec.marks.length - 1];
    const sim = new Simulation(scenario, {
      tier: spec.tier,
      hooks: {
        snapshot: (s) => {
          if (!marks.has(s.time)) return;
          at[s.time] = { hash: hasher.hash(s, GOLDEN_HASH_SKIP), parts: hasher.parts(s, GOLDEN_HASH_SKIP), burntAreaHa: s.stats.burntAreaHa, headRosKmh: s.stats.headRos * 3.6 };
          // What the last mark holds, to say by how much a browser differs when it does (the same fields the page captures).
          if (s.time === last)
            final = {
              spotFires: JSON.parse(JSON.stringify(s.spotFires)),
              moisture: b64(s.moisture),
              atm: s.atmosphere ? { u: b64(s.atmosphere.u), v: b64(s.atmosphere.v), w: b64(s.atmosphere.w) } : null,
              fireWind: s.fireWind ? { u: b64(s.fireWind.u), v: b64(s.fireWind.v) } : null,
            };
        },
      },
    });
    sim.spinUp();
    sim.advance(spec.until);
    const arrival = sim.stateView().fire.arrivalTime;
    index.push({
      id: spec.id,
      tier: spec.tier,
      until: spec.until,
      marks: spec.marks,
      node: { at, final, arrivalB64: Buffer.from(arrival.buffer, arrival.byteOffset, arrival.byteLength).toString('base64') },
    });
    console.log(`${spec.id}: ${(blob.byteLength / 1e6).toFixed(1)} MB scenario, ${((Date.now() - c0) / 1000).toFixed(1)} s`);
  }
  writeFileSync(resolve(outDir, 'index.json'), JSON.stringify({ skip: GOLDEN_HASH_SKIP, scenarios: index }));
} finally {
  await server.close();
}
process.exit(0);
