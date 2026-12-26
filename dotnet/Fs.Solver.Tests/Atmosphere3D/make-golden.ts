// Runs the TypeScript 3-D air over a night with a cold pool and a day with a fire, and writes a hash of everything it gives back:
// what no recording reaches (view, samples outside the domain, night cooling, checkpoint and restore). AirGoldenTests.cs does the same calls.
import { writeFileSync } from 'node:fs';
import { Atmosphere } from '../../../src/atmosphere/atmosphere';
import { analyticTerrain, featuresDouble, fuelDouble, hour, nightState, seriesOf } from '../../../src/atmosphere/testUtils';
import { insolation } from '../../../src/terrain';
import { Rng } from '../../../src/core/rng';

const T0 = 1_741_968_000_000; // 2025-03-14T16:00Z
const terrain = analyticTerrain(2400, 40, (x, y) => 500 + 300 * Math.exp(-(x * x + y * y) / (2 * 500 * 500)) - 80 * Math.exp(-(((y + 500) / 200) ** 2)));
const g = terrain.grid;
const n = g.nx * g.ny;
const hours = [
  hour(T0, 4, 300, { temperature: 10, relativeHumidity: 70 }),
  hour(T0 + 3600e3, 6, 320, { temperature: 12, relativeHumidity: 60 }),
  hour(T0 + 8 * 3600e3, 9, 250, { temperature: 30, relativeHumidity: 20 }),
  hour(T0 + 9 * 3600e3, 12, 270, { temperature: 32, relativeHumidity: 18 }),
];
const series = seriesOf(hours, { sourceElevation: 500 });
const a = new Atmosphere(terrain, undefined, fuelDouble(g), featuresDouble(terrain), 'standard', 2400, series, new Rng(3), { coupling: 1, scenarioStartMs: T0 });

const heat = new Float32Array(n);
const crown = new Float32Array(n);
const frontDist = new Float32Array(n);
const sep = new Float32Array(n);
const head = new Uint8Array(n);
const headX = new Float32Array(n);
const headY = new Float32Array(n);
for (let j = 0; j < g.ny; j++) {
  for (let i = 0; i < g.nx; i++) {
    const k = j * g.nx + i;
    const x = g.x0 + i * g.cellSize;
    const y = g.y0 + j * g.cellSize;
    const r = Math.sqrt((x + 300) * (x + 300) + y * y);
    if (r < 200) {
      heat[k] = 80;
      crown[k] = 0.5;
    }
    frontDist[k] = Math.max(0, r - 200);
    if (x > 200 && x < 500) sep[k] = 0.7;
    if (r >= 160 && r < 200 && x > -300) {
      head[k] = 1;
      headX[k] = 0.8;
      headY[k] = 0.6;
    }
  }
}

const out: Record<string, string> = {};
const bytes = new DataView(new ArrayBuffer(8));
/** FNV-1a 32 over the values as doubles, every NaN as one value. */
function hash(values: ArrayLike<number>): string {
  let h = 0x811c9dc5;
  for (let q = 0; q < values.length; q++) {
    bytes.setFloat64(0, Number.isNaN(values[q]!) ? 12345678.5 : values[q]!, true);
    for (let b = 0; b < 8; b++) h = Math.imul(h ^ bytes.getUint8(b), 0x01000193) >>> 0;
  }
  return h.toString(16).padStart(8, '0');
}

function snap(label: string): void {
  const s = a.state;
  for (const [name, v] of Object.entries(s)) out[`${label}.state.${name}`] = hash(v);
  const view = a.view();
  for (const name of ['levels', 'terrainHeight', 'surfaceU', 'surfaceV', 'u', 'v', 'w', 'thetaAnomaly', 'smoke'] as const) out[`${label}.view.${name}`] = hash(view[name]);
  out[`${label}.view.numbers`] = hash([view.nz, view.topM!, view.baseM!]);

  const r = new Rng(7);
  const samples: number[] = [];
  const turbulence: number[] = [];
  const at = new Float32Array(3);
  for (let q = 0; q < 300; q++) {
    const x = r.range(-1500, 1500);
    const y = r.range(-1500, 1500);
    const z = q % 10 === 0 ? r.range(2000, 9000) : r.range(-10, 800);
    a.sample(x, y, z, at);
    samples.push(at[0]!, at[1]!, at[2]!);
    a.sampleTurb(x, y, z, at);
    turbulence.push(at[0]!, at[1]!, at[2]!);
  }
  out[`${label}.samples`] = hash(samples);
  out[`${label}.turbulence`] = hash(turbulence);

  const winds = Array.from({ length: 7 }, () => new Float32Array(n));
  const ctx = { sep, frontDist, firePowerW: 5e8, plumeTopAGL: 900, slopeFlowOn: true, time: 0, headMask: head, headDirX: headX, headDirY: headY };
  a.surfaceWindForFire(g, winds[0]!, winds[1]!, winds[2]!, winds[3]!, winds[4]!, winds[5]!, winds[6]!, ctx);
  winds.forEach((w, i) => (out[`${label}.fireWind.${i}`] = hash(w)));
  const airT = new Float32Array(n);
  const airRho = new Float32Array(n);
  a.airAt(g, airT, airRho);
  out[`${label}.airT`] = hash(airT);
  out[`${label}.airRho`] = hash(airRho);

  const d = a.diagnostics();
  out[`${label}.diagnostics`] = hash([
    d.spunUp ? 1 : 0, d.inversion.present ? 1 : 0, d.inversion.dTheta, d.inversion.topASL, d.inversion.mixedLayerTopAGL, d.cHaines ?? -1, d.pft ?? -1,
    d.frH, d.nSquared, d.plumeTopASL, d.plumeLclASL, d.firePowerMW, d.maxUpdraft, d.uRidgeMedian,
  ]);
  out[`${label}.fireInfluence`] = hash(d.fireInfluence!);
  out[`${label}.heatFlux`] = hash(d.heatFlux!);
  out[`${label}.slopeFlow`] = hash(d.slopeFlow!);
  out[`${label}.step`] = hash([a.divergenceMetric(), a.stepLimit(), a.maxStableDt(), a.maxWindH, a.maxWindV]);
}

let t = T0;
function run(steps: number, fireFrom: number): void {
  for (let q = 0; q < steps; q++) {
    const dt = Math.min(a.maxStableDt(), 10);
    if (q >= fireFrom) a.addFireHeat(g, heat, crown);
    a.step(dt);
    t += dt * 1000;
    a.setTime(t);
  }
}

function phase(first: number, night: number, kbdi: number): void {
  a.setAmbient(hours[first]!, hours[first + 1]!);
  t = hours[first]!.time;
  a.setTime(t);
  a.setNightState(nightState(night));
  a.setSurfaceHeating(insolation(terrain, t), hours[first]!, kbdi, nightState(night));
}

phase(0, 5, 30);
snap('start');
run(30, 10);
snap('night');
phase(2, 0, 80);
run(20, 0);
snap('day');
const checkpoint = a.checkpoint();
const kept = t;
run(5, 0);
out['after.u'] = hash(a.state.u);
out['after.theta'] = hash(a.state.theta);
a.restore(checkpoint);
t = kept;
a.setTime(t);
run(5, 0);
out['restored.u'] = hash(a.state.u);
out['restored.theta'] = hash(a.state.theta);

writeFileSync(process.env.GOLDEN_OUT!, `${JSON.stringify(out, null, 1)}\n`);
