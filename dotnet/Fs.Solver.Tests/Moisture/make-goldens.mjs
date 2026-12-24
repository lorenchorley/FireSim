// Goldens of lane P2 from the TypeScript in Node 22: points (functions of numbers), behaviour (point fire models and
// FBI) and model (MoistureModel on a small synthetic terrain). No recording reaches these. From the repository root:
//   node dotnet/Fs.Solver.Tests/Moisture/make-goldens.mjs dotnet/Fs.Solver.Tests/Moisture/goldens
import { mkdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { gzipSync } from 'node:zlib';
import { createServer } from 'vite';

const out = resolve(process.argv[2]);
mkdirSync(out, { recursive: true });
const server = await createServer({ root: process.cwd(), configFile: false, logLevel: 'error', appType: 'custom', server: { middlewareMode: true, hmr: false } });
const load = (p) => server.ssrLoadModule(p);
const { encodeValue } = await load('/src/sim/remote/codec.ts');
const M = {};
for (const n of ['afdrs', 'air', 'availability', 'cellParams', 'fastMath', 'fuelPhysics', 'params', 'model', 'night', 'testing'])
  Object.assign(M, await load(`/src/fuel/moisture/${n}.ts`));
const F = {};
for (const n of ['behaviour', 'fbi', 'mcarthur', 'spotting', 'vesta2012', 'params'])
  Object.assign(F, await load(`/src/fire/models/${n}.ts`));
const physics = await load('/src/core/physics.ts');
const terrainLib = await load('/src/terrain/index.ts');
const synth = await load('/src/terrain/testing/synthetic.ts');

const save = (name, value) => writeFileSync(join(out, name), gzipSync(encodeValue(value), { level: 9 }));

let seed = 0x2545f491;
const rnd = () => {
  seed = (seed + 0x6d2b79f5) >>> 0;
  let t = seed;
  t = Math.imul(t ^ (t >>> 15), t | 1);
  t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
  return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
};
const round = (x, d = 2) => Math.round(x * 10 ** d) / 10 ** d;
const U = (lo, hi, d = 2) => round(lo + (hi - lo) * rnd(), d);
const int = (lo, hi) => lo + Math.floor(rnd() * (hi - lo + 1));
const pick = (a) => a[Math.floor(rnd() * a.length)];
const maybe = (p, f) => (rnd() < p ? f() : undefined);
// An edge value now and then: thresholds, signed zeros and the values JSON cannot carry.
const E = (lo, hi, edges = [], d = 2) => (rnd() < 0.2 ? pick([...edges, NaN, 0]) : U(lo, hi, d));

// --- points ------------------------------------------------------------------------------------------------------
const points = {};
const table = (name, rows, gen, f) => {
  const args = [];
  const res = [];
  let arity = 0;
  for (let i = 0; i < rows; i++) {
    const a = gen(i);
    arity = a.length;
    args.push(...a);
    const r = f(...a);
    res.push(typeof r === 'boolean' ? (r ? 1 : 0) : r);
  }
  points[name] = { arity, args: Float64Array.from(args), out: Float64Array.from(res) };
};

const tc = () => E(-25, 60, [-60, 80, 90, 243.5]);
const rh = () => E(0, 105, [100, 60, 1, -5]);
const month = () => int(1, 12);
const lmst = () => E(0, 24, [7, 19, 12, 17]);
const cloud = () => E(0, 1, [0.6, 1]);
const wind = () => E(0, 90, [-1, 3, 5]);
const FAMS = ['forest', 'wetForest', 'grass', 'heath', 'pine', 'none'];

table('forestMoisture', 60, () => [int(1, 3), tc(), rh()], M.forestMoisture);
table('wetForestMoisture', 30, () => [int(0, 1), tc(), rh()], (n, t, h) => M.wetForestMoisture(!!n, t, h));
table('heathMc1', 30, () => [tc(), rh()], M.heathMc1);
table('rainMemoryMc2', 40, () => [E(0, 40, [-1, 1]), E(0, 72, [-1])], M.rainMemoryMc2);
table('grassMoisture', 30, () => [tc(), rh()], M.grassMoisture);
table('pineMoisture', 30, () => [tc(), rh()], M.pineMoisture);
table('forestPeriod', 150, () => [lmst(), month(), cloud()], M.forestPeriod);
table('isSummerHalf', 14, (i) => [i], M.isSummerHalf);
table('isAfdrsNight', 40, () => [lmst()], M.isAfdrsNight);
table('afdrsMoisture', 200, () => [int(0, 5), tc(), rh(), lmst(), month(), cloud(), E(0, 30), E(0, 60)], (f, ...a) => M.afdrsMoisture(FAMS[f], ...a));
table('afdrsMoistureCode', 100, () => [int(0, 5), tc(), rh(), int(1, 3), int(0, 1), E(0, 30)], (f, t, h, p, n, mc) => M.afdrsMoistureCode(f, t, h, p, !!n, mc));
table('familyCode', 6, (i) => [i], (i) => M.familyCode(FAMS[i]));

table('lapseRate', 150, () => [E(-30, 70, [5, 15]), E(1, 800), rnd() < 0.3 ? NaN : U(50, 2500)], (s, r, b) => M.lapseRate(s, r, Number.isNaN(b) ? undefined : b));
const forcing = (tS, tdS, zS, lapse, dTheta, hInv, dewLapse) => ({ tS, tdS, zS, lapse, dTheta, hInv, dewLapse });
const air = () => [U(-10, 45), U(-20, 25), U(0, 1500), U(6.5, 9.8), E(0, 6, [3]), E(20, 300, [150]), U(0, 2.5), U(0, 2000), E(0, 600, [150])];
const airArgs = [];
const cellAirOut = [];
for (let i = 0; i < 120; i++) {
  const a = air();
  const f = forcing(...a.slice(0, 7));
  const o = [0, 0];
  M.cellAir(f, a[7], a[8], o);
  airArgs.push(...a);
  cellAirOut.push(o[0], o[1], M.coldPoolTerm(f, a[7], a[8]));
}
points.cellAir = { arity: 9, args: Float64Array.from(airArgs), out: Float64Array.from(cellAirOut) };
table('isThermalBelt', 60, () => [E(0, 400, [75, 225]), 150, pick([75, 40])], M.isThermalBelt);

const medians = [];
for (const n of [0, 1, 2, 3, 4, 7, 8, 31, 32, 101]) {
  for (const dirty of [false, true]) {
    const v = Array.from({ length: n }, () => (dirty && rnd() < 0.3 ? pick([NaN, Infinity, -Infinity, -0, 0]) : U(-5, 5, 0)));
    medians.push({ v: Float64Array.from(v), f32: M.medianOf(Float32Array.from(v)), f64: M.medianOf(Float64Array.from(v)) });
  }
}

const df = () => E(0, 10, [-1, 12]);
const kbdi = () => E(0, 200, [-5, 250]);
const wrf = () => E(2, 7, [3, 5, 6]);
table('fuelAvailabilityMk2', 40, () => [df()], M.fuelAvailabilityMk2);
table('wetForestC1', 80, () => [kbdi(), wrf(), int(0, 1)], (k, w, c) => M.wetForestC1(k, w, !!c));
table('fuelAvailabilityWet', 100, () => [df(), kbdi(), wrf(), int(0, 1)], (d, k, w, c) => M.fuelAvailabilityWet(d, k, w, !!c));
table('wetForestValidated', 20, () => [wrf()], M.wetForestValidated);
table('faBlendWeight', 150, () => [E(-40, 60, [20, 40]), E(0, 360, [315, 135])], M.faBlendWeight);
table('cellAvailability', 150, () => [int(0, 5), df(), kbdi(), wrf(), E(0, 1, [1])], (f, ...a) => M.cellAvailability(FAMS[f], ...a));
table('afdrsAvailability', 100, () => [int(0, 5), df(), kbdi(), wrf()], (f, ...a) => M.afdrsAvailability(FAMS[f], ...a));

const fastT = () => E(-70, 95, [-60, 80, 79.999, -60.001]);
const fastH = () => E(-5, 108, [0, 100, 99.999]);
table('esatFast', 80, () => [fastT()], M.esatFast);
table('rateTempFast', 60, () => [fastT()], M.rateTempFast);
table('vanWagnerEdFast', 120, () => [fastH(), fastT()], M.vanWagnerEdFast);
table('vanWagnerRateFast', 120, () => [fastH(), E(0, 9, [], 3), fastT()], M.vanWagnerRateFast);
table('expNegFast', 80, () => [E(-1, 45, [40, 39.999])], M.expNegFast);
const expTables = [];
for (const [a, step, n] of [[0.0858, 1, 49], [1.3, 0.25, 30], [0.01, 600, 8]]) {
  const o = new Float64Array(n);
  M.fillExpTable(o, a, step);
  expTables.push({ a, step, out: o });
}

const h100 = () => E(0.5, 101, [1, 100], 3);
table('vanWagnerEd', 80, () => [h100(), tc()], M.vanWagnerEd);
table('vanWagnerEw', 80, () => [h100(), tc()], M.vanWagnerEw);
table('vanWagnerRate', 100, () => [h100(), wind(), tc()], M.vanWagnerRate);
table('referenceRate', 1, () => [], () => M.referenceRate());
table('timeLagRatio', 150, () => [h100(), wind(), tc(), int(0, 1)], (h, w, t, wet) => M.timeLagRatio(h, w, t, !!wet));
table('relaxMoisture', 120, () => [E(2, 40), E(2, 40), E(0.3, 5), E(0, 90000, [-600])], M.relaxMoisture);
const cover = () => E(0, 1, [-0.2, 1.3, 0.999]);
const lai = () => E(0, 5);
const sunEl = () => E(-30, 80, [0, 5, -5]);
table('beamTransmittance', 100, () => [cover(), lai(), sunEl()], M.beamTransmittance);
table('diffuseTransmittance', 60, () => [cover(), lai()], M.diffuseTransmittance);
table('longwaveCooling', 100, () => [cover(), sunEl(), cloud()], M.longwaveCooling);
table('litterWind', 60, () => [wind(), E(0, 6, [-1])], M.litterWind);
table('fuelTemperature', 100, () => [tc(), E(0, 1100), E(0, 6), E(0, 4)], M.fuelTemperature);
table('fuelHumidity', 60, () => [E(0, 60), tc()], M.fuelHumidity);
const colArgs = [];
const colOut = [];
for (let i = 0; i < 100; i++) {
  const a = [U(-10, 45), E(1, 100), E(0, 900), E(0, 400), cover(), lai(), sunEl(), E(0, 4), cloud()];
  const [tC, h, direct, diffuse, c, l, s, uF, cf] = a;
  const r = M.columnEmc({ tC, rh: h, direct, diffuse, cover: c, lai: l, sunElevDeg: s, uF, cloudFrac: cf });
  colArgs.push(...a);
  colOut.push(r.sF, r.tF, r.hF, r.e);
}
points.columnEmc = { arity: 9, args: Float64Array.from(colArgs), out: Float64Array.from(colOut) };
table('droughtDamping', 40, () => [df()], M.droughtDamping);
table('gullyOffsetBase', 60, () => [E(-60, 30, [-30, -15, -5]), int(0, 1)], (t, g) => M.gullyOffsetBase(t, !!g));
table('gullyKbdiFade', 30, () => [kbdi()], M.gullyKbdiFade);
table('interceptionCapacity', 20, () => [cover()], M.interceptionCapacity);
table('dryingClockRate', 40, () => [E(0, 1100)], M.dryingClockRate);
table('rainMemory', 60, () => [E(0, 40, [-1]), E(0, 72)], M.rainMemory);
table('dewStore', 150, () => [E(0, 0.3), tc(), tc(), E(0, 900), E(0, 3, [-1], 3)], M.dewStore);
table('dewTerm', 30, () => [E(0, 0.3)], M.dewTerm);
table('ignitionProbability', 150, () => [tc(), E(0, 60)], M.ignitionProbability);

// The catalogue of the moisture module, in FuelType order.
const typeDefaults = Object.keys(M.MOISTURE_TYPE_DEFAULTS).map((k) => ({ type: Number(k), ...M.MOISTURE_TYPE_DEFAULTS[k] }));
const fuelParams = await load('/src/fuel/params.ts');
save('points.bin.gz', { points, medians, expTables, typeDefaults, moistureParams: M.MOISTURE_PARAMS, fuelParams: fuelParams.FUEL_PARAMS });

// --- behaviour ---------------------------------------------------------------------------------------------------
const behaviour = [];
const inputOf = () => {
  const type = int(0, 12);
  const i = F.defaultBehaviourInput(type, {
    u10Ms: E(0, 30, [1.3]), mPct: E(1, 40, [4, 20]), df: U(0, 10, 1),
    tC: maybe(0.8, () => U(5, 45, 1)), rh: maybe(0.8, () => U(3, 95, 0)), curing: maybe(0.8, () => U(0, 100, 0)),
  });
  const set = (p, k, f) => {
    if (rnd() < p) {
      const v = f();
      if (v === undefined) delete i[k];
      else i[k] = v;
    }
  };
  set(0.3, 'fuelClass', () => pick([5, 16, 22, 35, 39, 48, 57]));
  set(0.4, 'slopeDeg', () => U(-45, 45, 1));
  set(0.3, 'kbdi', () => U(0, 200, 0));
  set(0.1, 'fuelAvailability', () => U(0, 1));
  set(0.2, 'wrf', () => pick([undefined, 3, 4, 5, 5.5]));
  set(0.15, 'wetForest', () => rnd() < 0.5);
  set(0.15, 'grassState', () => pick(['natural', 'grazed', 'eatenOut']));
  set(0.15, 'underWoodland', () => rnd() < 0.5);
  set(0.15, 'canopyHeightEff', () => U(2, 40, 1));
  set(0.1, 'canopyCover', () => E(0, 1));
  set(0.1, 'canopyHeight', () => E(0, 40));
  if (rnd() < 0.15) {
    delete i.surfaceLoad;
    delete i.nearSurfaceLoad;
    delete i.elevatedLoad;
    i.fineFuelLoad = E(0, 30);
    set(0.5, 'barkLoad', () => undefined);
    set(0.5, 'canopyLoad', () => undefined);
  } else if (rnd() < 0.2) {
    set(0.5, 'surfaceLoad', () => undefined);
    set(0.5, 'nearSurfaceLoad', () => U(0, 4));
  }
  return i;
};
const OBJECT = { fireBehaviour: F.fireBehaviour, vestaMk2: F.vestaMk2, grassland: F.grassland, heath: F.heath, pine: F.pine };
const optsOf = () => ({
  ...(rnd() < 0.5 ? { mk2Mixing: pick(['coded', 'normalised']) } : {}),
  ...(rnd() < 0.5 ? { heathModel: pick(['refit2024', 'v1']) } : {}),
  ...(rnd() < 0.5 ? { eatenOutLowWind: pick(['continuous', 'published']) } : {}),
  ...(rnd() < 0.5 ? { fbiTables: pick(['fbitg', 'pyroxl2024']) } : {}),
});
for (let n = 0; n < 160; n++) {
  const input = inputOf();
  const fn = n < 100 ? 'fireBehaviour' : pick(Object.keys(OBJECT));
  const opts = maybe(0.25, optsOf);
  const r = OBJECT[fn]({ ...input }, opts);
  behaviour.push({ fn, input, opts, out: r, params: F.cellParamsFromInput(input, fn === 'fireBehaviour' ? undefined : { vestaMk2: 'vesta2', grassland: 'grass', heath: 'heath', pine: 'pine' }[fn]) });
}
for (let n = 0; n < 60; n++) {
  const input = inputOf();
  behaviour.push({ fn: 'vesta2012', input, out: F.vesta2012Behaviour(input) });
  behaviour.push({ fn: 'mcArthurMk5', input, out: F.mcArthurMk5Behaviour(input) });
  if (n < 40) behaviour.push({ fn: 'heathModelSpread', input, out: F.heathModelSpread(input) });
}

const fbi = [];
for (let n = 0; n < 200; n++) {
  const type = int(0, 12);
  const w = { time: Date.UTC(2026, int(0, 11), int(1, 28), int(0, 23), int(0, 59)), temperature: U(2, 45, 1), relativeHumidity: U(3, 95, 0), windSpeed10: U(0, 25, 1), windDir10: 300 };
  if (rnd() < 0.5) w.cloudCover = U(0, 100, 0);
  const args = { type, w, lon: U(-180, 180, 1), df: U(0, 10, 1), kbdi: U(0, 200, 0) };
  const opts = {};
  if (rnd() < 0.3) opts.fuelClass = pick([5, 16, 22, 35, 39, 48]);
  if (rnd() < 0.3) opts.curing = U(0, 100, 0);
  if (rnd() < 0.3) opts.rain48 = U(0, 30, 1);
  if (rnd() < 0.3) opts.hoursSinceRain = U(0, 60, 0);
  if (rnd() < 0.1) opts.moisture = U(2, 30, 1);
  if (rnd() < 0.3) opts.fbiTables = pick(['fbitg', 'pyroxl2024']);
  fbi.push({ ...args, opts, out: F.afdrsFbi(type, w, args.lon, args.df, args.kbdi, opts), table: F.fbiTableFor(type, opts.fuelClass) });
}

const fire = {};
const tableOf = (name, rows, gen, f) => {
  table(name, rows, gen, f);
  fire[name] = points[name];
  delete points[name];
};
const metric = () => E(0, 160000, [99, 100, 750, 4000, 10000, 30000, 90000, -5], 0);
tableOf('fbiFromMetric', 200, () => [int(0, 7), metric()], (t, m) => F.fbiFromMetric(m, Object.values(t < 4 ? F.FBI_TABLES_FBITG : F.FBI_TABLES_PYROXL_2024)[t % 4]));
tableOf('ffdi', 100, () => [tc(), rh(), wind(), df()], F.ffdi);
tableOf('mk5RosMh', 60, () => [E(0, 200), E(0, 40)], (f, w) => F.mk5(f, w).rosMh);
tableOf('mk5FlameHeight', 60, () => [E(0, 200), E(0, 40)], (f, w) => F.mk5(f, w).flameHeight);
tableOf('mk5SpottingKm', 60, () => [E(0, 200), E(0, 130)], (f, w) => F.mk5(f, w).spottingKm);
tableOf('spottingRaw', 120, () => [E(0, 20000), wind(), E(0, 4, [0.5])], F.spottingRaw);
tableOf('spottingEnvelope', 200, () => [E(0, 15000, [1000, 150, -5]), wind(), E(0, 4)], F.spottingEnvelope);
tableOf('vesta2012PhiM', 60, () => [E(0, 30, [4, 20])], F.vesta2012PhiM);
tableOf('vesta2012R0', 150, () => [wind(), E(0, 4), E(0, 4), E(0, 40, [20]), E(0, 1), wrf()], F.vesta2012R0);
tableOf('vesta2012Ros', 100, () => [wind(), E(0, 4), E(0, 4), E(0, 40), E(0, 30), E(0, 1), wrf()], F.vesta2012Ros);
const ratings = [0, 5, 11, 12, 23, 24, 49, 50, 99, 100, 250, NaN, -1].map((v) => ({ v, rating: F.ratingFromFbi(v), display: F.fireDangerRating(v) }));
const legacy = [0, 11.9, 12, 24.9, 25, 49.9, 50, 74.9, 75, 99.9, 100, 200, NaN].map((v) => ({ v, rating: F.legacyFfdiRating(v) }));
save('behaviour.bin.gz', { behaviour, fbi, fire, ratings, legacy });

// --- model -------------------------------------------------------------------------------------------------------
const H = 3.6e6;
const hashBytes = (a) => {
  const b = new Uint8Array(a.buffer, a.byteOffset, a.byteLength);
  let h = 0x811c9dc5;
  for (let i = 0; i < b.length; i++) h = Math.imul(h ^ b[i], 0x01000193) >>> 0;
  return h;
};
const FIELDS = ['field', 'afdrs', 'anomaly', 'fuelTemp', 'airT', 'airRH', 'availability'];
const hashes = (m) => Object.fromEntries(FIELDS.map((f) => [f, hashBytes(m[f])]));

const grid = synth.testGrid(510, 30);
const terrain = terrainLib.buildTerrain(grid, synth.randomHills(grid, 3, 12, 220), 'synthetic');
const derived = terrainLib.terrainDerived(terrain);
const cells = terrain.elevation.length;
const TYPES = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
const fuel = M.uniformFuel(terrain, (k) => TYPES[(k * 7 + 3) % TYPES.length], (k) => ((k * 7919) % 101) / 100);
for (let k = 0; k < cells; k += 23) fuel.moistureOffset[k] = 2.5;
for (let k = 5; k < cells; k += 31) fuel.canopyCover[k] = NaN;

const models = [];
const run = (name, opts) => {
  const t0 = M.lmstMs(opts.date[0], opts.date[1], opts.date[2], opts.hour);
  const series = M.diurnalSeries(t0 - opts.back * H, opts.back + 30, opts.shape, { lat: -33.7, lon: 150.3 }, opts.zS, opts.night);
  if (opts.daily) series.daily = opts.daily;
  if (opts.rainLast20) series.rainLast20 = opts.rainLast20;
  const night = M.spinUpStableNight(series, t0);
  const nightAtT0 = { ...night };
  const m = new M.MoistureModel(terrain, fuel, derived, opts.params, opts.local ? M.localMoistureCellParams : undefined);
  m.initialise(series, t0, opts.drought, night);
  const rec = {
    name, local: !!opts.local, series, t0, drought: opts.drought, night: nightAtT0, params: opts.params, afterInit: hashes(m), warnings: m.warnings, steps: [],
    breakdowns: [0, 1, 7, 100, cells - 1].map((k) => ({ k, b: m.breakdown(k) })),
    familyAt: [0, 1, 2, 3, 4].map((k) => m.familyAt(k)),
  };
  let t = t0;
  const loc = series.location;
  for (const [i, dt] of opts.dts.entries()) {
    const next = t + Math.max(0, dt) * 1000;
    M.integrateStableNight(night, series, t, next, 600);
    const w = { ...series.hours.find((x) => x.time >= next), time: next };
    if (opts.rainAt === i) w.precipitation = 4;
    const sun = terrainLib.insolation(terrain, next, { cloudCover: w.cloudCover, location: loc });
    const u10 = Float32Array.from({ length: cells }, (_, k) => (i === 2 && k % 37 === 0 ? NaN : i === 2 && k % 41 === 0 ? -1 : 0.2 + (k % 11) * 0.6));
    const ctx = {
      time: next, lmstHour: physics.lmstHour(next, loc.lon), month: new Date(next + (loc.lon / 15) * H).getUTCMonth() + 1,
      sunElevation: terrainLib.solarPosition(next, loc.lat, loc.lon).elevation, cloudFrac: (w.cloudCover ?? 0) / 100, u10,
      burnt: i < 3 ? new Uint8Array(0) : Uint8Array.from({ length: cells }, (_, k) => (k % 13 === 0 ? 1 : 0)),
      kbdi: opts.drought.kbdi + i, df: Math.min(10, opts.drought.df + 0.1 * i), night: { ...night },
      airT: i === 1 ? Float32Array.from({ length: cells }, (_, k) => (k % 29 === 0 ? NaN : w.temperature + (k % 5))) : undefined,
    };
    if (i === 4) m.setAirOffset(1.5, -0.5);
    m.update(w, sun, dt, ctx);
    const step = { dt, w, sun, ctx, airOffset: i === 4 ? { t: 1.5, td: -0.5 } : undefined, after: hashes(m) };
    if (i === 1) step.checkpoint = m.checkpoint();
    rec.steps.push(step);
    t = next;
  }
  rec.final = Object.fromEntries(FIELDS.map((f) => [f, m[f].slice()]));
  rec.finalBreakdowns = [0, 1, 7, 13, 100, cells - 1].map((k) => ({ k, b: m.breakdown(k) }));
  rec.finalCheckpoint = m.checkpoint();
  models.push(rec);
};
const rainy = (t0) => (t) => (Math.abs(t - (t0 - 40 * H)) < 1 ? 6 : Math.abs(t - (t0 - 9 * H)) < 1 ? 2.5 : 0);
const day = M.lmstMs(2026, 10, 15, 14);
run('spring afternoon after rain', {
  date: [2026, 10, 15], hour: 14, back: 200, zS: 500, drought: { kbdi: 80, df: 7 },
  shape: { tMin: 10, tMax: 29, td: 5, uDay: 4, uNight: 1, cloud: 10, dir: 300, rain: rainy(day) },
  params: { calibrationWarnPp: 0 },
  dts: [600, 600, 600, 0, 600, 3 * 3600, -600],
});
const winter = M.lmstMs(2026, 6, 20, 3);
run('winter night, short series, no look-up table', {
  date: [2026, 6, 20], hour: 3, back: 20, zS: 700, night: { dThetaMax: 6, hInv: 150 }, drought: { kbdi: 20, df: 3 },
  shape: { tMin: 2, tMax: 14, td: 1, uDay: 3, uNight: 0.5, cloud: 0, dir: 270, rain: rainy(winter) },
  daily: [{ date: '2026-06-17', rain: 8, tMax: 14 }, { date: '2026-06-18', rain: 0, tMax: 15 }, { date: '2026-06-19', rain: 3, tMax: 13 }],
  local: true,
  params: { spinUpLut: false, calibrationWarnPp: 0 },
  dts: [600, 600, 3600, 600, 600, 6 * 3600], rainAt: 2,
});
run('summer morning, hourly rain totals', {
  date: [2027, 1, 12], hour: 9.5, back: 0, zS: 300, drought: { kbdi: 140, df: 9.5 },
  shape: { tMin: 18, tMax: 40, td: 8, uDay: 7, uNight: 2, cloud: 40, dir: 320 },
  local: true,
  rainLast20: [0, 0, 0, 1.2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 5, 0, 0, 0, 0, 0.4],
  daily: [{ date: '2027-01-09', rain: 20, tMax: 30 }, { date: '2027-01-10', rain: 1, tMax: 33 }],
  params: { calibrationWarnPp: 0 },
  dts: [600, 600, 600, 600, 600, 1800],
});
// Dates as the daily history can give them, for the private date parsing.
const dates = ['2026-06-19', '2025-02-30', '2024-02-29', '2026-13-01', '2026-00-10', '2026-12-32', '2026-1-5', 'x', ''].map((s) => ({ s, ms: Date.parse(`${s}T00:00:00Z`) }));
const fixed = [];
for (let i = 0; i < 200; i++) {
  const x = i < 20 ? [0, -0, 0.005, -0.005, 1.005, 2.675, -2.675, 0.125, 0.375, -0.125, 1e-9, -1e-9, 123456.785, 1.5, 2.5, -1.5, 0.045, 100, NaN, Infinity][i] : U(-30, 30, 3);
  const digits = i < 20 ? (i === 13 || i === 14 || i === 15 ? 0 : 2) : int(0, 4);
  fixed.push({ x, digits, s: x.toFixed(digits) });
}
save('model.bin.gz', { terrain, derived, fuel, models, dates, fixed });
await server.close();
console.log('points', Object.keys(points).length, 'behaviour', behaviour.length, 'fbi', fbi.length, 'models', models.length, 'warnings', models.map((m) => m.warnings.length));
