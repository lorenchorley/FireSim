// Runs the TypeScript fast-tier air, and the pure functions no recording reaches, over generated inputs, and writes the
// inputs and every output as one codec frame. FastTierGoldenTests.cs does the same calls in the same order.
import { writeFileSync } from 'node:fs';
import { gzipSync } from 'node:zlib';
import { createAtmosphere } from '../../../src/atmosphere';
import { buildProfile, pressureAt } from '../../../src/atmosphere/profile';
import { interpolateHour } from '../../../src/atmosphere/weatherInterp';
import { plumeColumn, pyroFirepowerThreshold, briggsRise, byramNc, cHaines } from '../../../src/atmosphere/plume';
import { anabaticSpeed, katabaticSpeed, sensibleHeatFlux, crownLayerFraction, expLayerFraction } from '../../../src/atmosphere/surface';
import { analyticTerrain, featuresDouble, fuelDouble, hour, nightState, seriesOf } from '../../../src/atmosphere/testUtils';
import { packWind, unpackWind, windPackErrorBound } from '../../../src/core/airPack';
import { Rng } from '../../../src/core/rng';
import { encodeValue } from '../../../src/sim/remote/codec';

const T0 = 1_704_067_200_000; // 2024-01-01T00:00Z
const terrain = analyticTerrain(1600, 100, (x, y) => 600 + 250 * Math.exp(-((x / 500) ** 2)) - 120 * Math.exp(-(((y + 400) / 300) ** 2)) + 0.03 * x);
const g = terrain.grid;
const n = g.nx * g.ny;
const fuel = fuelDouble(g);
for (let k = 0; k < n; k++) {
  fuel.type[k] = k % 13;
  fuel.canopyCover[k] = (k % 7) / 10;
  fuel.canopyHeight[k] = 5 + (k % 23);
}
const features = featuresDouble(terrain);
const crest = new Int32Array(16 * n);
for (let s = 0; s < 16; s++) for (let k = 0; k < n; k++) crest[s * n + k] = features.crest(k, s * 22.5)?.kCrest ?? -1;

const levels = [850, 700, 500].map((hPa, i) => ({ hPa, height: [1500, 3100, 5800][i]!, temperature: [22, 9, -8][i]!, relativeHumidity: [25, 35, 20][i]!, windSpeed: [9, 14, 22][i]!, windDir: [320, 290, 270][i]! }));
const hourA = hour(T0 + 2 * 3600e3, 6, 340, { pressureLevels: levels, boundaryLayerHeight: 1800, surfacePressure: 935, dewPoint: 6, cloudCover: 20 });
const hourB = hour(T0 + 3 * 3600e3, 9, 240, { pressureLevels: levels.map((l) => ({ ...l, temperature: l.temperature - 2, windDir: l.windDir - 40 })), boundaryLayerHeight: 1400, surfacePressure: 933, windGust10: 14 });
const series = seriesOf([hourA, hourB], { upperAirSource: 'model', sourceElevation: 640 });
const synth = [
  hour(T0 + 12 * 3600e3, 3, 45, { windProfile: [{ heightAGL: 80, speed: 6, dir: 50 }, { heightAGL: 120, speed: 7, dir: 55 }] }),
  hour(T0 + 13 * 3600e3, 4, 80, { windProfile: [{ heightAGL: 80, speed: 8, dir: 90 }], temperature: 14, relativeHumidity: 70 }),
];
const series2 = seriesOf(synth, { upperAirSource: 'synthetic' });
const windEdits = [{ kind: 'wind' as const, id: 'w1', x: 200, y: -300, radius: 600, speed: 11, dir: 200, time: 600 }];

const r = new Rng(12345);
const fill = (lo: number, hi: number, m = n) => Float32Array.from({ length: m }, () => lo + (hi - lo) * r.next());
const total = fill(100, 900);
const sep = Float32Array.from({ length: n }, (_, k) => (k % 5 === 0 ? (k % 3) / 3 : 0));
const frontDist = Float32Array.from({ length: n }, (_, k) => (k % 11 === 0 ? Infinity : 20 * (k % 90)));
const headMask = Uint8Array.from({ length: n }, (_, k) => (k % 2 ? 1 : 0));
const headDirX = fill(-1, 1);
const headDirY = fill(-1, 1);
const heat = Array.from({ length: 8 }, (_, s) => Float32Array.from({ length: n }, (_, k) => (Math.abs((k % g.nx) - 12) < 3 && Math.abs(Math.floor(k / g.nx) - 8 - s / 2) < 2 ? 40 + 300 * r.next() : 0)));

const log: unknown[] = [];
const rec = (v: unknown) => log.push(structuredClone(v)); // a copy: the air hands out its own arrays
const sun = (el: number) => ({ total, direct: total, shaded: new Uint8Array(n), sunAzimuth: 30, sunElevation: el, ghi: 500, dni: 700, dhi: 100 });
const out = () => Array.from({ length: 7 }, () => new Float32Array(n));
const winds = (a: ReturnType<typeof createAtmosphere>, ctx: object) => {
  const o = out();
  a.surfaceWindForFire(g, o[0]!, o[1]!, o[2]!, o[3]!, o[4]!, o[5]!, o[6]!, ctx as never);
  rec(o);
};
const air = (a: ReturnType<typeof createAtmosphere>) => {
  const t = new Float32Array(n);
  const rho = new Float32Array(n);
  a.airAt(g, t, rho);
  rec([t, rho]);
};
const points = (a: ReturnType<typeof createAtmosphere>) => {
  const s: unknown[] = [];
  for (let q = 0; q < 24; q++) {
    const x = -1500 + 130 * q;
    const y = 1100 - 97 * q;
    const z = q < 20 ? 2 + q * q * 3 : 6000;
    const w = new Float32Array(3);
    const tu = new Float32Array(3);
    a.sample(x, y, z, w);
    a.sampleTurb(x, y, z, tu);
    s.push(w, tu);
  }
  rec(s);
};
const ctxPlain = { sep, frontDist, firePowerW: 0, plumeTopAGL: 0, slopeFlowOn: true, time: 0 };
const ctxHead = { sep, frontDist, firePowerW: 4e9, plumeTopAGL: 1200, slopeFlowOn: true, time: 0, coupling: 0.8, headMask, headDirX, headDirY };
const ctxFire = { sep, frontDist, firePowerW: 4e9, plumeTopAGL: NaN, slopeFlowOn: false, time: 0 };

const a = createAtmosphere(terrain, undefined, fuel, features, 'fast', 1600, series, new Rng(5), { cellSize: 200, windEdits, scenarioStartMs: hourA.time, coupling: 1 } as never) as never as ReturnType<typeof createAtmosphere> & {
  setNightState(s: unknown): void;
  setCoupling(c: number): void;
  setWindEdits(e: unknown[], t: number): void;
  ambient: unknown;
};
a.setAmbient(hourA, hourB);
a.setTime(hourA.time + 300e3);
rec(a.ambient);
winds(a, ctxPlain);
air(a);
points(a);
rec(a.diagnostics());
a.setSurfaceHeating(sun(38), a.ambient as never, 90, nightState(0));
winds(a, ctxPlain);
air(a);
for (const h of heat) {
  a.addFireHeat(g, h, h);
  a.step(30);
}
winds(a, ctxHead);
winds(a, ctxFire);
points(a);
rec(a.diagnostics());
rec(a.view());
a.setTime(hourA.time + 1500e3);
rec(a.ambient);
winds(a, ctxHead);
a.setSurfaceHeating(sun(-12), a.ambient as never, 90, nightState(4, 180));
winds(a, ctxFire);
air(a);
rec(a.diagnostics());
a.setNightState(nightState(1.5, 180));
a.setCoupling(0.4);
winds(a, ctxFire);
air(a);
const ck = a.checkpoint();
const later = () => {
  a.setTime(hourB.time - 200e3);
  winds(a, ctxHead);
  a.addFireHeat(g, heat[3]!, heat[3]!);
  a.step(60);
  winds(a, ctxHead);
  rec(a.view());
  rec(a.diagnostics());
};
later();
a.restore(ck);
later();
a.setWindEdits([], hourA.time);
winds(a, ctxPlain);

const b = createAtmosphere(terrain, undefined, fuel, features, 'fast', 1600, series2, new Rng(6), { cellSize: 200 } as never);
b.setAmbient(synth[0]!, synth[1]!);
b.setTime(synth[0]!.time + 2000e3);
winds(b, ctxFire);
air(b);
points(b);
rec(b.diagnostics());

// Pure functions.
for (const f of [0, 0.1, 0.5, 0.73, 1]) {
  rec(interpolateHour(hourA, hourB, f));
  rec(interpolateHour(synth[0]!, synth[1]!, f));
  rec(interpolateHour(hourA, synth[1]!, f));
}
const profiles = [buildProfile(hourA, series, 500, 400), buildProfile(hourB, series, 500, 400), buildProfile(synth[0]!, series2, 500, 400), buildProfile(synth[1]!, series2, 500, 900), buildProfile(hourA, seriesOf([hourA]), 500, 400)];
for (const p of profiles) {
  rec(p);
  for (const [power, area] of [[0, 0], [5e8, 1e4], [8e9, 4e5], [6e10, 3e6]] as const) {
    const pl = plumeColumn(p, power, area, 700, 1.05, 303);
    rec(pl);
    rec(pyroFirepowerThreshold(p, pl, 700));
  }
  rec(pressureAt(p, 2345));
}
for (let q = 0; q < 60; q++) {
  const u = fill(0, 1, 8);
  rec(u);
  const qh = -200 + 700 * u[0]!;
  rec([
    briggsRise(1e8 + 5e10 * u[0]!, 20 * u[1]!, 1e-3 * u[2]!, 1.05, 300),
    byramNc(5e7 * u[0]!, 20 * u[1]!, 3 * u[2]!, 1.05, 300),
    cHaines(10 + 25 * u[0]!, -5 + 20 * u[1]!, -20 + 30 * u[2]!),
    sensibleHeatFlux(1000 * u[0]!, 0.3 * u[1]!, 270 + 40 * u[2]!, u[3]!, 200 * u[4]!),
    anabaticSpeed(qh, 300 * u[1]!, 1.1, 295),
    katabaticSpeed(qh, 300 * u[1]!, 1000 * u[2]!, u[3]!, 1.1, 285),
    expLayerFraction(10 * u[0]!, 10 + 200 * u[1]!, 30),
    crownLayerFraction(30 * u[0]!, 30 + 100 * u[1]!, 40 * u[2]!),
  ]);
}
const wu = fill(-30, 30, 500);
const wv = fill(-8, 8, 500);
const ww = new Float32Array(500);
wu[3] = NaN;
wv[4] = Infinity;
const packed = packWind(wu, wv, ww)!;
rec([packed.q, packed.scale, unpackWind(packed), windPackErrorBound(packed)]);

const inputs = {
  terrain,
  fuel,
  features: { ...features, crest: undefined },
  crest,
  hourA,
  hourB,
  synth,
  series,
  series2,
  windEdits,
  total,
  sep,
  frontDist,
  headMask,
  headDirX,
  headDirY,
  heat,
  wu,
  wv,
  ww,
};
const bytes = gzipSync(encodeValue({ inputs, log }), { level: 9 });
writeFileSync(process.env.GOLDEN_OUT!, bytes);
console.log(`${log.length} records, ${bytes.length} bytes`);
