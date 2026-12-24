// The scenarios of airView.oracle.test.ts, airView.edges.test.ts and integration.test.ts, run by TypeScript: a hash of every view,
// sample and fire wind. AirViewCarriedTests.cs and AirIntegrationTests.cs make the same calls in the same order.
import { writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { Atmosphere } from '../../../src/atmosphere/atmosphere';
import { DiagnosticWind } from '../../../src/atmosphere/diagnosticWind';
import { analyticTerrain, ctxFor, featuresDouble, fireWinds, fuelDouble, hour, katoombaTerrain, nightState, runFor, seriesOf } from '../../../src/atmosphere/testUtils';
import { Rng } from '../../../src/core/rng';
import type { AtmosphereView, Terrain, WeatherHour, WeatherSeries, WindEdit } from '../../../src/core/types';
import { setNodePublicDir } from '../../../src/data/assets';
import { computeTerrainFeatures } from '../../../src/fire/terrainFeatures';
import { insolation, terrainDerived } from '../../../src/terrain';

setNodePublicDir(join(process.env.FS_REPO_ROOT!, 'public') + '/');

const HOURS: WeatherHour[] = [0, 1, 2].map((q) => hour(Date.UTC(2025, 0, 5, q), 8 + q, 270 + 20 * q));
const SERIES = seriesOf(HOURS, { sourceElevation: 600 });
const CLIFF = analyticTerrain(6000, 40, (x, y) => 400 + (x > 0 ? 180 : 0) + 500 * Math.max(0, 1 - Math.hypot(x + 1500, y - 800) / 700));
const FLAT = analyticTerrain(6000, 40, () => 650);

const out: Record<string, string> = {};
const bytes = new DataView(new ArrayBuffer(8));
function hash(values: ArrayLike<number>): string {
  let h = 0x811c9dc5;
  for (let q = 0; q < values.length; q++) {
    bytes.setFloat64(0, Number.isNaN(values[q]!) ? 12345678.5 : values[q]!, true);
    for (let b = 0; b < 8; b++) h = Math.imul(h ^ bytes.getUint8(b), 0x01000193) >>> 0;
  }
  return h.toString(16).padStart(8, '0');
}

interface Engine {
  sample(x: number, y: number, zAgl: number, o: Float32Array): void;
  view(): AtmosphereView;
  groundAt(x: number, y: number): number;
  grid: { nx: number; ny: number; dx: number; Hp: number; zMin: number; nz: number; zetaC: Float64Array; J: Float64Array; zs: Float64Array; grid: { x0: number; y0: number } };
}

function spin(a: Atmosphere, seconds: number): void {
  for (let t = 0; t < seconds - 1e-9; ) {
    const dt = Math.min(a.maxStableDt(), seconds - t);
    a.step(dt);
    t += dt;
  }
}

function standard(terrain: Terrain, seconds = 120, hiRes?: any, tier: 'standard' | 'high' = 'standard'): Atmosphere {
  const a = new Atmosphere(terrain, hiRes, fuelDouble(terrain.grid), featuresDouble(terrain), tier, 6000, SERIES, new Rng(3));
  a.setAmbient(HOURS[0]!, HOURS[1]!);
  a.setTime(HOURS[0]!.time);
  spin(a, seconds);
  return a;
}
function fast(terrain: Terrain, edits: WindEdit[] = [], frac = 0.37, series: WeatherSeries = SERIES, hours = HOURS, hiRes?: any): DiagnosticWind {
  const a = new DiagnosticWind(terrain, hiRes, fuelDouble(terrain.grid), featuresDouble(terrain), 'fast', 6000, series, new Rng(4));
  if (edits.length) a.setWindEdits(edits, hours[0]!.time);
  a.setAmbient(hours[0]!, hours[1]!);
  a.setTime(hours[0]!.time + frac * 3600e3);
  a.setSurfaceHeating(insolation(terrain, hours[0]!.time), hours[0]!, 30, nightState(0));
  a.step(10);
  return a;
}

function points(eng: Engine, seed: number): number[][] {
  const g = eng.grid;
  const x0 = g.grid.x0;
  const y0 = g.grid.y0;
  const xe = x0 + (g.nx - 1) * g.dx;
  const ye = y0 + (g.ny - 1) * g.dx;
  const rng = new Rng(seed);
  const result: number[][] = [];
  const xy: number[][] = [
    [x0, y0],
    [xe, y0],
    [x0, ye],
    [xe, ye],
    [x0 + 1e-9, y0 + 0.5 * g.dx],
    [xe - 1e-9, ye - 0.5 * g.dx],
    [x0 - 300, y0 + 2000],
    [xe + 300, ye - 1000],
    [x0 + 2000, y0 - 500],
    [x0 + 3000, ye + 500],
  ];
  for (let q = 0; q < 12; q++) {
    const i = 1 + Math.floor(rng.next() * (g.nx - 2));
    const j = 1 + Math.floor(rng.next() * (g.ny - 2));
    xy.push([x0 + i * g.dx, y0 + j * g.dx]);
    xy.push([x0 + (i + rng.next()) * g.dx, y0 + (j + rng.next()) * g.dx]);
  }
  for (const [x, y] of xy as [number, number][]) {
    const ground = eng.groundAt(x, y);
    const c = Math.min(g.ny - 1, Math.max(0, Math.round((y - y0) / g.dx))) * g.nx + Math.min(g.nx - 1, Math.max(0, Math.round((x - x0) / g.dx)));
    const zsC = g.zs[c]!;
    const aglOfZeta = (zeta: number): number => zsC + zeta * g.J[c]! - ground;
    const hs: number[] = [0, 0.001, 0.5, 1.9, 5, 30, 120, 800, 1999];
    for (let k = 0; k < g.nz; k++) {
      const e = aglOfZeta(g.zetaC[k]!);
      for (const d of [-1e-3, 0, 1e-3]) hs.push(e + d);
    }
    hs.push(aglOfZeta(g.zetaC[0]! * 0.5), aglOfZeta(g.zetaC[0]! * 0.999), aglOfZeta(g.zetaC[0]! * 1.001));
    hs.push(aglOfZeta(g.Hp * 0.999), aglOfZeta(g.Hp * 0.9999));
    for (const agl of hs) if (agl >= 0 && Number.isFinite(agl)) result.push([x, y, agl]);
  }
  // Above the model top, where the engine holds its lid.
  const top = g.zMin + g.Hp;
  for (const [x, y] of [[-2000, 0], [0, 0], [1800, -2400]] as const) for (const dz of [1, 50, 500, 5000]) result.push([x, y, top + dz - eng.groundAt(x, y)]);
  return result;
}

function viewHash(v: AtmosphereView): string {
  const names = ['levels', 'terrainHeight', 'surfaceU', 'surfaceV', 'u', 'v', 'w', 'thetaAnomaly', 'smoke'] as const;
  return names.map((n) => hash(v[n])).join('.') + '.' + hash([v.nz, v.topM!, v.baseM!]);
}

function record(label: string, a: Atmosphere | DiagnosticWind, seed: number): void {
  const eng = a as unknown as Engine;
  const pts = points(eng, seed);
  const o = new Float32Array(3);
  const samples: number[] = [];
  for (const [x, y, agl] of pts as [number, number, number][]) {
    eng.sample(x, y, agl, o);
    samples.push(o[0]!, o[1]!, o[2]!);
  }
  out[`${label}.points`] = hash(pts.flat());
  out[`${label}.samples`] = hash(samples);
  out[`${label}.view`] = viewHash(a.view());
}

record('cliff.standard', standard(CLIFF), 5);
record('cliff.high', standard(CLIFF, 120, undefined, 'high'), 5);
record('flat.standard', standard(FLAT), 5);
record('cliff.fast', fast(CLIFF), 6);
record('flat.fast', fast(FLAT), 6);

const edit: WindEdit = { kind: 'wind', id: 'e1', x: -500, y: 500, radius: 900, speed: 18, dir: 90, time: 600 };
for (const [name, frac] of [['0', 0], ['half', 0.5], ['end', 0.9999]] as const) record(`cliff.edit-${name}`, fast(CLIFF, [edit], frac), 7);

const turning = [hour(Date.UTC(2025, 0, 5, 0), 9, 250), hour(Date.UTC(2025, 0, 5, 1), 14, 340), hour(Date.UTC(2025, 0, 5, 2), 12, 20)];
const turningSeries = seriesOf(turning, { sourceElevation: 600 });
[0, 0.1666, 0.25, 0.5, 0.75, 0.8333, 1, 1.4].forEach((frac, q) => record(`cliff.turning-${q}`, fast(CLIFF, [], frac, turningSeries, turning), 11));

{
  const { terrain, hiRes } = await katoombaTerrain(6000, 30);
  record('katoomba.standard', standard(terrain, 90, hiRes), 8);
  record('katoomba.fast', fast(terrain, [], 0.61, SERIES, HOURS, hiRes), 9);
}

{
  const { terrain, hiRes } = await katoombaTerrain(6000, 30);
  const features = computeTerrainFeatures(terrain, terrainDerived(terrain), hiRes);
  const t0 = Date.UTC(2025, 9, 15, 3);
  const hrs = [0, 1].map((q) => hour(t0 + q * 3600e3, 6, 280, { temperature: 28 }));
  const s = seriesOf(hrs, { sourceElevation: 715 });
  const n = terrain.grid.nx * terrain.grid.ny;
  for (const tier of ['fast', 'standard'] as const) {
    const a =
      tier === 'fast'
        ? new DiagnosticWind(terrain, hiRes, fuelDouble(terrain.grid), features, tier, 6000, s, new Rng(2))
        : new Atmosphere(terrain, hiRes, fuelDouble(terrain.grid), features, tier, 6000, s, new Rng(2));
    a.setAmbient(hrs[0]!, hrs[1]!);
    a.setTime(t0);
    a.setSurfaceHeating(insolation(terrain, t0), hrs[0]!, 80, nightState(0));
    if (tier === 'standard') runFor(a, 600);
    const r = fireWinds(a, terrain, ctxFor(terrain));
    const label = `integration.${tier}`;
    out[`${label}.wind`] = [r.u, r.v, r.bu, r.bv, r.iu, r.iv, r.ridge].map((v) => hash(v)).join('.');
    const d = a.diagnostics();
    out[`${label}.diagnostics`] = hash([d.uRidgeMedian, d.frH, d.nSquared]);
    out[`${label}.slopeFlow`] = hash(d.slopeFlow!);
    const T = new Float32Array(n);
    const R = new Float32Array(n);
    a.airAt(terrain.grid, T, R);
    out[`${label}.air`] = `${hash(T)}.${hash(R)}`;
  }
}

writeFileSync(process.env.GOLDEN_OUT!, `${JSON.stringify(out, null, 1)}\n`);
