// Goldens of lane P1 from the TypeScript in Node 22, for the functions that no recording reaches (and for inputs that
// reach other branches). Outputs: scalars exact, typed arrays as {$ta, n, h} (FNV-1a of the bytes). From the repository root:
//   node dotnet/Fs.Solver.Tests/TerrainFuel/make-goldens.mjs dotnet/Fs.Solver.Tests/TerrainFuel/goldens
import { mkdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { gzipSync } from 'node:zlib';
import { createServer } from 'vite';

const out = resolve(process.argv[2]);
mkdirSync(out, { recursive: true });
const server = await createServer({ root: process.cwd(), configFile: false, logLevel: 'error', appType: 'custom', server: { middlewareMode: true, hmr: false } });
const load = (p) => server.ssrLoadModule(p);
const A = await load('/src/terrain/analysis.ts');
const S = await load('/src/terrain/solar.ts');
const H = await load('/src/terrain/hillshade.ts');
const T = await load('/src/fire/terrainFeatures.ts');
const grid = await load('/src/core/grid.ts');
const geo = await load('/src/core/geo.ts');
const synth = await load('/src/terrain/testing/synthetic.ts');
const F = {};
for (const n of ['catalogue', 'hazard', 'accumulation', 'fuelMap', 'history', 'infer', 'polygon', 'svtm', 'edits', 'params'])
  Object.assign(F, await load(`/src/fuel/${n}.ts`));

const KINDS = { Float32Array: 'f32', Float64Array: 'f64', Uint8Array: 'u8', Uint16Array: 'u16', Int32Array: 'i32', Uint32Array: 'u32', Int8Array: 'i8' };
const fnv = (a) => {
  const b = new Uint8Array(a.buffer, a.byteOffset, a.byteLength);
  let h = 0x811c9dc5;
  for (let i = 0; i < b.length; i++) h = Math.imul(h ^ b[i], 16777619) >>> 0;
  return h.toString(16).padStart(8, '0');
};
/** A value as the descriptors of the probes: what C# compares against. */
function desc(v) {
  if (typeof v === 'number') return Object.is(v, -0) ? { $num: '-0' } : Number.isFinite(v) ? v : { $num: String(v) };
  if (v === null || typeof v !== 'object') return v;
  if (ArrayBuffer.isView(v)) return { $ta: KINDS[v.constructor.name], n: v.length, h: fnv(v) };
  if (Array.isArray(v)) return v.map(desc);
  const o = {};
  for (const [k, x] of Object.entries(v)) if (x !== undefined && typeof x !== 'function') o[k] = desc(x);
  return o;
}
/** An input: typed arrays in full. */
function full(v) {
  if (typeof v === 'number') return desc(v);
  if (v === null || typeof v !== 'object') return v;
  if (ArrayBuffer.isView(v) || Array.isArray(v)) return Array.from(v, full);
  const o = {};
  for (const [k, x] of Object.entries(v)) if (x !== undefined && typeof x !== 'function') o[k] = full(x);
  return o;
}
const save = (name, value) => {
  const bytes = gzipSync(JSON.stringify(value), { level: 9 });
  writeFileSync(join(out, name), bytes);
  console.log(name, bytes.length, 'bytes');
};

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
const times = (n, f) => Array.from({ length: n }, (_, i) => f(i));

// --- terrain -------------------------------------------------------------------------------------------------------
const origin = { lat: -33.7, lon: 150.3 };
const mkGrid = (nx, ny, cellSize) => ({ nx, ny, cellSize, x0: -((nx - 1) * cellSize) / 2, y0: -((ny - 1) * cellSize) / 2, origin });

function elevationOf(g, kind) {
  if (kind === 'hills') {
    const z = synth.randomHills(g, 7, 30, 220);
    for (let k = 0; k < z.length; k++) z[k] += (rnd() - 0.5) * 3;
    return z;
  }
  if (kind === 'holes') {
    const z = synth.randomHills(g, 3, 12, 180);
    for (let k = 0; k < z.length; k++) if (rnd() < 0.06) z[k] = pick([NaN, Infinity, -Infinity, -32768, 9001]);
    for (let j = 0; j < 4; j++) for (let i = 0; i < 4; i++) z[j * g.nx + i] = NaN;
    return z;
  }
  if (kind === 'flat') return new Float32Array(g.nx * g.ny).fill(500);
  if (kind === 'gorge') return synth.ewGorge(g, 300, 90, 900);
  if (kind === 'saddle') return synth.saddleRidge(g, 300, 250, 120, 400);
  if (kind === 'mesa') return synth.mesa(g, 240, 80);
  if (kind === 'valley') return synth.nsValley(g, 0.004, 0.05);
  if (kind === 'steps') return synth.surface(g, (x, y) => Math.round((x + 2 * y) / 90) * 10 + Math.round(Math.abs(x) / 120) * 5);
  if (kind === 'none') return new Float32Array(g.nx * g.ny).fill(NaN);
  return synth.plane(g, 0.3, -0.2);
}

const terrainCases = [
  { name: 'hills', nx: 41, ny: 37, h: 30, kind: 'hills' },
  { name: 'fine', nx: 30, ny: 34, h: 10, kind: 'hills' },
  { name: 'holes', nx: 23, ny: 19, h: 30, kind: 'holes' },
  { name: 'flat', nx: 9, ny: 7, h: 30, kind: 'flat' },
  { name: 'gorge', nx: 25, ny: 25, h: 30, kind: 'gorge' },
  { name: 'saddle', nx: 31, ny: 21, h: 30, kind: 'saddle' },
  { name: 'mesa', nx: 17, ny: 17, h: 30, kind: 'mesa' },
  { name: 'valley', nx: 21, ny: 33, h: 30, kind: 'valley' },
  { name: 'steps', nx: 27, ny: 22, h: 25, kind: 'steps' },
  { name: 'tiny', nx: 2, ny: 2, h: 30, kind: 'plane' },
  { name: 'row', nx: 8, ny: 1, h: 30, kind: 'plane' },
  { name: 'nodata', nx: 5, ny: 4, h: 30, kind: 'none' },
];

const terrains = [];
for (const c of terrainCases) {
  const g = mkGrid(c.nx, c.ny, c.h);
  const z = elevationOf(g, c.kind);
  const inputZ = Float32Array.from(z);
  const opts = c.name === 'fine' ? { thresholds: { cliffSlopeDeg: 30, tpiMin: 0.5 } } : undefined;
  let t;
  try {
    t = A.buildTerrain(g, z, 'golden ' + c.name, opts);
  } catch (e) {
    console.log('buildTerrain threw for', c.name, e.message);
    continue;
  }
  const d = A.terrainDerived(t);
  const rec = { name: c.name, grid: full(g), elevation: full(inputZ), opts: opts ? full(opts) : null, terrain: desc(t), derived: desc(d), elevationOut: desc(t.elevation) };
  const n = g.nx * g.ny;
  if (c.ny > 1) {
    const feat = T.computeTerrainFeatures(t, d);
    const data = {};
    for (const k of ['flowAcc', 'drainage', 'trench', 'gullyAxis', 'gullyBase', 'saddle', 'ridge', 'cliff', 'narrowValley', 'slope30', 'valleyDrop', 'crestRise', 'crestDist', 'receiver', 'ascent']) data[k] = feat[k];
    rec.features = desc(data);
    rec.crest = [];
    for (const from of [0, 47, 180, 292.5, -90, 725, NaN]) {
      const found = new Uint8Array(n);
      const D = new Float64Array(n);
      const zc = new Float64Array(n);
      const rel = new Float64Array(n);
      const kc = new Int32Array(n);
      for (let k = 0; k < n; k += 3) {
        const r = feat.crest(k, from);
        if (r) {
          found[k] = 1;
          D[k] = r.d;
          zc[k] = r.zCrest;
          rel[k] = r.relief;
          kc[k] = r.kCrest;
        }
      }
      const sector = feat.crestSector(from);
      rec.crest.push({ from: desc(from), found: desc(found), d: desc(D), zCrest: desc(zc), relief: desc(rel), kCrest: desc(kc), sector: desc(sector) });
    }
    const filled = T.priorityFloodFill(g, t.elevation);
    const recv = T.d8Receivers(g, filled);
    const flow = T.flowAccumulation(g, recv);
    rec.flow = { filled: desc(filled), recv: desc(recv), acc: desc(flow.acc), order: desc(flow.order), mainDonor: desc(flow.mainDonor) };
  }
  const up = new Float64Array(n);
  const dirSlope = new Float64Array(n);
  const lMax = new Float64Array(n);
  const lMin = new Float64Array(n);
  const across = new Float64Array(n);
  const axis = new Float64Array(n);
  const down = new Float64Array(n);
  for (let k = 0; k < n; k++) {
    up[k] = A.upslopeAzimuth(t, k);
    dirSlope[k] = A.directionalSlopeDeg(t, k, (k * 37) % 360);
    const h = A.hessianAt(t, k);
    lMax[k] = h.lambdaMax;
    lMin[k] = h.lambdaMin;
    across[k] = h.acrossValleyAzimuth;
    axis[k] = A.valleyAxisAzimuth(t, k);
    down[k] = A.downValleyAzimuth(t, k);
  }
  rec.points = { upslope: desc(up), directional: desc(dirSlope), lambdaMax: desc(lMax), lambdaMin: desc(lMin), across: desc(across), axis: desc(axis), down: desc(down) };
  rec.shelter = [[0, 300], [135, 90], [251, 600], [NaN, 300], [90, 0]].map(([from, max]) => ({ from: desc(from), max, out: desc(A.windShelter(t, from, max)) }));
  rec.relief = desc(A.reliefStats(t));
  rec.hillshade = [[315, 45, 1], [90, 10, 2.5], [0, 89, 1]].map(([az, el, zf]) => ({ az, el, zf, out: desc(H.hillshade(t, az, el, zf)) }));
  rec.multi = [null, { azimuths: [10, 130, 250], elevation: 20, zFactor: 1.7 }, { weighting: 'equal' }, { azimuths: [] }].map((o) => ({ opts: o, out: desc(H.multiHillshade(t, o ?? undefined)) }));
  // Sun on this terrain: shadows (with exact halves in the cache key), sky view and irradiance.
  const shadowCalls = [[45, 12], [45.004, 12.004], [45.005, 12], [123.125, 5.125], [123.12, 5.13], [123.13, 5.125], [180, -3], [200.5, 0], [271.3, 89.95], [0, 1], [359.995, 33.335]];
  for (let q = 0; q < 14; q++) shadowCalls.push([U(0, 360), U(0.5, 40)]);
  for (let q = 0; q < 13; q++) shadowCalls.push([100 + q, 20]);
  shadowCalls.push([45, 12], [45.001, 12], [100, 20]);
  rec.shadows = shadowCalls.map(([az, el]) => ({ az, el, out: desc(S.castShadows(t, az, el)) }));
  rec.svf = [16, 5, 8].map((dirs) => ({ dirs, out: desc(S.skyViewFactor(t, dirs)) }));
  const t0 = Date.UTC(2019, 11, 21, 2);
  const insolationCases = [
    [t0, undefined],
    [t0 - 7 * 3.6e6, {}],
    [t0 + 5.5 * 3.6e6, { cloudCover: 60 }],
    [t0 - 3 * 3.6e6, { ghi: 300, albedo: 0.3, linkeTurbidity: 4.5 }],
    [t0, { ghi: 5000 }],
    [t0, { ghi: -5, location: { lat: 52, lon: 3 } }],
    [t0, { ghi: NaN, cloudCover: NaN }],
    [NaN, undefined],
    [t0 + 12 * 3.6e6, undefined],
  ];
  rec.insolation = insolationCases.map(([time, o]) => ({ time: desc(time), opts: o ? full(o) : null, out: desc(S.insolation(t, time, o)) }));
  if (c.nx <= 25) {
    const dailyCases = [
      [t0, undefined],
      [Date.UTC(2020, 5, 21, 2), { stepMinutes: 60, cloudCover: 30 }],
      [t0, { stepMinutes: 120, location: { lat: 80, lon: 10 } }],
      [Date.UTC(2020, 5, 21, 2), { stepMinutes: 120, location: { lat: 80, lon: 10 } }],
    ];
    rec.daily = dailyCases.map(([time, o]) => ({ time, opts: o ? full(o) : null, out: desc(S.dailyInsolation(t, time, o)) }));
  }
  terrains.push(rec);
}

// Fine elevations for slopeAtScale and the sub-cell statistics.
const hiresCases = [];
for (const [fireN, fireH, ratio] of [[12, 30, 3], [15, 20, 2], [6, 30, 1]]) {
  const fine = mkGrid(fireN * ratio, fireN * ratio, fireH / ratio);
  const fz = synth.randomHills(fine, 11, 25, 90);
  for (let k = 0; k < fz.length; k++) fz[k] += (rnd() - 0.5) * 12;
  const fire = mkGrid(fireN, fireN, fireH);
  const z = new Float32Array(fireN * fireN);
  for (let j = 0; j < fireN; j++) for (let i = 0; i < fireN; i++) z[j * fireN + i] = fz[j * ratio * fine.nx + i * ratio];
  const inputZ = Float32Array.from(z);
  const t = A.buildTerrain(fire, z, 'golden hires');
  const hiRes = { grid: fine, elevation: fz };
  const feat = T.computeTerrainFeatures(t, A.terrainDerived(t), hiRes);
  const stats = T.subCellSlopeStats(fire, hiRes);
  const stats20 = T.subCellSlopeStats(fire, hiRes, 20);
  hiresCases.push({
    grid: full(fire), elevation: full(inputZ), fine: full(fine), fineElevation: full(fz),
    slope30: desc(T.slopeAtScale(t, hiRes)), slope90: desc(T.slopeAtScale(t, hiRes, 90)), slope30NoFine: desc(T.slopeAtScale(t)),
    stats: desc(stats), stats20: desc(stats20), cliff: desc(feat.cliff), featureSlope30: desc(feat.slope30),
  });
}

const azimuths = [0, 22.5, 22.4999, 67.5, 337.5, 359.99, -45, 720, 1e9, NaN, Infinity, -0, ...times(40, () => U(-720, 720))];
save('terrain.json.gz', {
  terrains,
  hires: hiresCases,
  compass: azimuths.map((a) => ({ a: desc(a), point: A.compassPoint(a), aspect: A.aspectName(a) })),
});

// --- solar -----------------------------------------------------------------------------------------------------------
const lat = () => pick([U(-90, 90, 4), -33.7, 51.5, 0, 66.6, -78, 89.9, -89.9]);
const when = () => Math.floor(Date.UTC(1970, 0, 1) + rnd() * 90 * 365.25 * 86400000) - pick([0, 0, 2e12]);
const positions = times(250, () => {
  const t = when();
  const la = lat();
  const lo = U(-180, 180, 4);
  return { t, lat: la, lon: lo, position: desc(S.solarPosition(t, la, lo)), times: desc(S.sunTimes(t, la, lo)) };
});
const el = () => pick([U(-10, 90, 3), U(-1, 6, 4), 0, -0.575, 5, 85, 90]);
const irradiance = times(250, () => {
  const e = el();
  const alt = U(-50, 3000);
  const tl = U(1, 7);
  const au = U(0.98, 1.02, 4);
  const cloud = pick([U(-20, 120), 0, 100]);
  const ghi = pick([U(-50, 1500), 0]);
  return {
    el: e, alt, tl, au, cloud, ghi,
    extra: desc(S.extraterrestrial(au)), airMass: desc(S.airMass(e)), haurwitz: desc(S.clearSkyGhiHaurwitz(e)),
    clear: desc(S.clearSkyIrradiance(e, alt, tl, au)), attenuation: desc(S.cloudAttenuation(cloud)), erbs: desc(S.erbsDecomposition(ghi, e, au)),
  };
});
const horizontal = times(200, () => {
  const sun = S.solarPosition(Date.UTC(2020, 0, 1) + Math.floor(rnd() * 366 * 86400000), -33.7, 150.3);
  const alt = U(0, 1500);
  const opts = pick([{}, { cloudCover: U(-10, 110) }, { ghi: U(-10, 1500) }, { ghi: 0 }, { linkeTurbidity: U(2, 6) }, { ghi: U(100, 900), cloudCover: 50 }]);
  return { time: desc(sun), sun: full(sun), alt, opts, out: desc(S.horizontalIrradiance(sun, alt, opts)) };
});
save('solar.json.gz', { positions, irradiance, horizontal });

// --- catalogue, hazard, accumulation, inference ----------------------------------------------------------------------
const tfi = (c) => {
  const o = { ...c };
  if (o.tfi === 'avoid') {
    delete o.tfi;
    o.tfiAvoid = true;
  } else o.tfiAvoid = false;
  return o;
};
const overrides = (o) => (o.tfi === 'avoid' ? { ...tfi(o) } : { ...o });
const catalogue = {
  types: times(13, (i) => desc(tfi(F.FUEL_TYPES[i]))),
  classes: F.FUEL_CLASSES.map((c) => desc({ ...c, overrides: overrides(c.overrides) })),
  resolved: times(64, (i) => desc(tfi(F.resolveClass(i - 4)))),
  colours: times(15, (i) => F.fuelColour(i - 1)),
  tfi: times(F.FUEL_CLASS_COUNT, (i) => desc([F.tfiMinYears(F.resolveClass(i), 'minSfaz', 12), F.tfiMinYears(F.resolveClass(i), 'minLmz', 7.5)])),
};

const LAYERS = ['surface', 'nearSurface', 'elevated', 'bark'];
const RATINGS = ['Low', 'Moderate', 'High', 'Very High', 'Extreme'];
const hazard = {
  ratings: LAYERS.flatMap((l) => RATINGS.map((r) => ({ layer: l, rating: r, fhs: F.fhsFromRating(l, r) }))),
  points: times(300, () => {
    const layer = pick(LAYERS);
    const fhs = pick([U(-1, 5, 3), 0, 0.5, 1.5, 2.5, 3, 3.25, 3.5, 3.75, 4, NaN]);
    const lo = pick([U(-1, 25, 3), 0, 1, 2, 5, 8, 12, 14, 20, 21, NaN]);
    const rating = F.ratingFromFhs(layer, fhs);
    return {
      layer, fhs: desc(fhs), load: desc(lo), loadFromFhs: desc(F.loadFromFhs(layer, fhs)), fhsFromLoad: desc(F.fhsFromLoad(layer, lo)),
      bark: desc(F.barkHazardFromLoad(lo)), litter: desc(F.loadFromLitterDepthMm(fhs)), rating: rating === 'None' ? null : rating,
    };
  }),
};

const YEAR = F.YEAR_MS;
const T0 = Date.UTC(2019, 11, 1);
const randomRecords = () => {
  const n = pick([0, 1, 1, 2, 3, 5, 9]);
  let t = T0 - U(1, 90) * YEAR;
  const tb = [];
  const kind = [];
  for (let q = 0; q < n; q++) {
    tb.push(Math.round(t));
    kind.push(int(0, 3));
    t += pick([U(0, 15), U(0, 3), 0]) * YEAR;
  }
  return { tb, kind };
};
const paramSets = [undefined, { patchiness: 0.3, editBurnPatchiness: 0.6 }, { postFireTsfMin: 0, postFireTsfMax: 99, postFireWeightUnknownSeverity: 0.8 }, { postFireWeightUnknownSeverity: 0 }];
const accumulation = times(400, () => {
  const classId = pick([int(0, 48), 4, 5, 10, 30, 4]);
  const { tb, kind } = randomRecords();
  const h = F.makeCellHistory(Math.max(1, tb.length));
  h.n = tb.length;
  h.tb.set(tb);
  h.kind.set(kind);
  const t0 = pick([T0, T0 + U(0, 3) * YEAR]);
  const paramSet = int(0, paramSets.length - 1);
  const P = F.resolveFuelParams(paramSets[paramSet]);
  const severity = int(0, 2);
  const olson = [U(0, 20), U(0, 20), U(0, 1), U(-3, 30)];
  const state = F.accumulate(F.resolveClass(classId), h, t0, P, severity, F.makeFuelState());
  return {
    classId, tb, kind, t0, paramSet, severity, state: desc(state), eligible: F.postFireEligible(F.resolveClass(classId)),
    weight: F.postFireWeight(severity, P), olsonIn: olson, olson: desc(F.olson(...olson)),
  };
});

const infer = times(600, () => {
  const z = pick([U(0, 2200), 1400, 1600, 1601, 1750]);
  const slope = pick([U(0, 70), 45, 55, 10, 15]);
  const aspect = pick([U(0, 360), 90, 270, 180, NaN]);
  const landform = int(0, 10);
  const cliff = pick([0, U(0, 1), 0.2, 0.3]);
  const h = pick([U(0, 45), NaN, 2, 3, 8, 25]);
  const c = pick([U(0, 1), NaN, 0.1, 0.2, 0.5, 0.6]);
  return [desc(z), desc(slope), desc(aspect), landform, desc(cliff), desc(h), desc(c), F.inferCell(z, slope, aspect, landform, cliff, h, c, F.FUEL_PARAMS)];
});
save('fuel.json.gz', { catalogue, hazard, accumulation, paramSets: paramSets.map((p) => p ?? null), infer });

// --- polygons, vegetation, history, fuel map and edits ---------------------------------------------------------------
const PG = mkGrid(40, 30, 30);
const proj = new geo.LocalProjection(origin);
const lonLat = (x, y) => {
  const ll = proj.toLatLon(x, y);
  return [ll.lon, ll.lat];
};
const randomRing = (cx, cy, r, n, closed, snap) => {
  const pts = times(n, (i) => {
    const a = (i / n) * 2 * Math.PI + rnd() * 0.5;
    const rr = r * (0.3 + rnd());
    let x = cx + rr * Math.cos(a);
    let y = cy + rr * Math.sin(a);
    if (snap) {
      x = PG.x0 + Math.round((x - PG.x0) / 15) * 15;
      y = PG.y0 + Math.round((y - PG.y0) / 15) * 15;
    }
    return [x, y];
  });
  if (closed) pts.push([pts[0][0], pts[0][1]]);
  return pts;
};
const polygons = times(60, (q) => {
  const rings = times(int(1, 3), () => randomRing(U(-700, 700), U(-550, 550), U(20, 500), pick([3, 4, 5, 8, 40, 90]), rnd() < 0.5, q % 3 === 0));
  const flat = rings.map((r) => Float64Array.from(r.flat()));
  const lattice = q % 2 ? F.cellCentreLattice(PG) : F.subPointLattice(PG, 3);
  const spans = [];
  const filled = new F.ScanlineRasteriser().rasterise(flat, lattice, (j, i0, i1) => spans.push(j, i0, i1));
  const tests = times(20, () => {
    const x = U(-800, 800);
    const y = U(-600, 600);
    return [x, y, F.pointInRings(x, y, flat)];
  });
  const ll = rings.map((r) => r.map(([x, y]) => lonLat(x, y)));
  if (q % 4 === 0) ll.push([[150.3, -33.7], [150.31, -33.71]]);
  return {
    rings: flat.map((r) => full(r)), sub: q % 2 === 0, spans, filled, bounds: desc(F.ringsBounds(flat)), tests,
    lonLat: ll, minPoints: q % 5 === 0 ? 4 : 3, projected: desc(F.projectRings(ll, proj, q % 5 === 0 ? 4 : 3)),
  };
});
const lattices = { centre: F.cellCentreLattice(PG), sub3: F.subPointLattice(PG, 3), sub2: F.subPointLattice(PG, 2) };

const forms = ['Rainforests', 'Wet Sclerophyll Forests (Shrubby sub-formation)', 'Wet Sclerophyll Forests (Grassy sub-formation)', 'Dry Sclerophyll Forests (Shrubby sub-formation)',
  'Dry Sclerophyll Forests (Shrub/grass sub-formation)', 'Grassy Woodlands', 'Grasslands', 'Heathlands', 'Alpine Complex', 'Forested Wetlands', 'Saline Wetlands', 'Freshwater Wetlands',
  'Semi-arid Woodlands (Grassy sub-formation)', 'Arid Shrublands (Chenopod sub-formation)', 'Not classified', 'Something else', '', '  ', '  HEATHLANDS  ', 'Grassy\t\u00a0Woodlands', 'Freshwater\n wetlands\ufeff'];
const classNames = [...F.FUEL_CLASSES.map((c) => c.name), 'Cool Temperate Rainforests', 'Subtropical Rainforests', 'Montane Bogs and Fens', 'Coastal Floodplain Wetlands', 'Rainforests',
  'Montane and Alpine Bogs and Fens', 'Not classified', '', 'unknown class', '  sydney montane   dry sclerophyll forests ', 'Western Slopes Grassy Woodlands'];
const svtmToClass = times(500, () => {
  const form = pick(forms);
  const cls = rnd() < 0.5 ? '' : pick(classNames);
  const z = pick([U(0, 1500), 400, 1000, 999.9]);
  return [form, cls, z, F.svtmToClass(form, cls, z)];
});

const geoPolygon = (cx, cy, r) => {
  const outer = randomRing(cx, cy, r, int(3, 12), true, false).map(([x, y]) => lonLat(x, y));
  if (rnd() < 0.3) return [outer, randomRing(cx, cy, r * 0.3, 5, true, false).map(([x, y]) => lonLat(x, y))];
  if (rnd() < 0.1) return [outer.slice(0, 3)];
  return [outer];
};
const geometry = () => {
  const poly = () => geoPolygon(U(-600, 600), U(-450, 450), U(60, 600));
  return pick([
    { type: 'Polygon', coordinates: poly() },
    { type: 'Polygon', coordinates: poly() },
    { type: 'MultiPolygon', coordinates: [poly(), poly(), [], null] },
    { type: 'Point', coordinates: [150, -33] },
    null,
  ]);
};
const vegetationText = JSON.stringify({
  type: 'FeatureCollection',
  features: [
    ...times(70, () => ({
      type: 'Feature',
      properties: pick([null, {}, { vegForm: pick(forms), vegClass: pick(classNames), PCTID: int(1, 900) }, { vegForm: pick(forms), vegClass: null, PCTID: 'x' }, { vegForm: 'Freshwater Wetlands' }]),
      geometry: geometry(),
    })),
    null,
  ],
});
const vegetation = F.parseVegetation(JSON.parse(vegetationText));
const vegElevation = synth.randomHills(PG, 5, 20, 500);
const vegInput = Float32Array.from(vegElevation);
const vegTerrain = A.buildTerrain(PG, vegElevation, 'golden vegetation');
const raster = F.rasteriseVegetation(PG, vegetation, vegTerrain);

const DAY = 86400000;
const dateNear = (ms) => Math.round(ms + U(-400, 400) * DAY);
const fireProps = () => {
  const start = pick([T0 - U(0, 40) * YEAR, T0 - U(0, 40) * DAY, T0 + U(0, 5) * DAY, T0 - U(0, 3) * DAY]);
  return pick([
    { FireType: 1, FireYear: int(1970, 2020), StartDate: Math.round(start), EndDate: Math.round(start + U(0, 30) * DAY), Label: 'A', FireName: ' Big fire ', AreaHa: U(1, 900), VerDate: dateNear(T0) },
    { FireType: 2, FireYear: int(197000, 202099), StartDate: null, EndDate: null, Label: '  ', FireName: '' },
    { FireType: 2, StartDate: Math.round(start), EndDate: null, AreaHa: 'x', VerDate: dateNear(T0) },
    { FireType: 3, FireYear: int(2015, 2021) },
    { FireType: 1, FireYear: 2000, StartDate: Math.round(start), EndDate: Math.round(start - 11 * DAY), FireName: 'Lyrebird' },
    { FireType: 1, FireYear: 2001, StartDate: null, EndDate: Math.round(T0 - U(-300, 6000) * DAY) },
    { FireType: '1' },
    { FireYear: 2019 },
    { FireType: 2, FireYear: 2019, FireName: 'Now' },
    null,
  ]);
};
const historyText = JSON.stringify({
  type: 'FeatureCollection',
  features: times(120, () => ({ type: 'Feature', properties: fireProps(), geometry: rnd() < 0.05 ? {} : geometry() })),
});
const parsed = F.parseFireHistoryWithMeta(JSON.parse(historyText));
const recordText = (r) => desc({ ...r, rings: r.rings.map((ring) => ring.map((p) => [p[0], p[1]])) });
const t0s = [T0, T0 - 12 * YEAR, T0 + 2 * YEAR, Date.UTC(2020, 6, 1), Date.UTC(1995, 5, 29, 23)];
const vegClassIds = times(PG.nx * PG.ny, (k) => (raster.classId[k]));
const histories = t0s.map((t0) => {
  const selected = F.selectFires(parsed.records, t0);
  const h = F.rasteriseFireHistory(PG, parsed.records, t0, { verDate: parsed.verDate });
  const withClass = F.rasteriseFireHistory(PG, parsed.records, t0, { classId: raster.classId });
  const short = times(PG.nx * PG.ny, (k) => F.countShortIntervals(h.compact, k, 8));
  const rasterDesc = (x) => ({
    timeSinceFire: desc(x.timeSinceFire), lastFireKind: desc(x.lastFireKind), fireCount30: desc(x.fireCount30), fireCountTfi: desc(x.fireCountTfi),
    compact: desc(x.compact), included: x.included.length, activeFires: x.activeFires.length, warnings: x.warnings, source: x.source,
  });
  return {
    t0,
    status: parsed.records.map((r) => F.inclusionAt(r, t0)),
    included: selected.included.map((r) => r.label + '|' + F.burnTime(r)),
    active: selected.activeFires.map((r) => r.label + '|' + F.burnTime(r)),
    warnings: selected.warnings,
    raster: rasterDesc(h),
    withClass: rasterDesc(withClass),
    short: desc(Int32Array.from(short)),
  };
});
const dates = times(120, () => {
  const d = new Date(Math.floor(U(-3000, 3000) * YEAR)).toISOString().slice(0, 10);
  const n = int(-800, 800);
  const hour = int(0, 23);
  const season = pick([int(1900, 2100), 2001.5, 50]);
  return { date: d, n, hour, season, aest: F.aestTime(d, hour), added: F.addDays(d, n), mid: F.seasonMid(season) };
});

// The fuel map on a terrain with every input, then reads, summaries and a chain of edits.
const g = mkGrid(40, 30, 30);
const fz = synth.randomHills(g, 21, 25, 300);
for (let k = 0; k < fz.length; k++) fz[k] += 700 + (rnd() - 0.5) * 4;
const fzIn = Float32Array.from(fz);
const terrain = A.buildTerrain(g, fz, 'golden fuel');
const derived = A.terrainDerived(terrain);
const n = g.nx * g.ny;
const classId = new Uint8Array(n);
for (let j = 0; j < g.ny; j++) for (let i = 0; i < g.nx; i++) classId[j * g.nx + i] = 0;
const blocks = times(80, () => pick([int(0, 48), int(13, 48), 255, 255, 4, 30, 60, 34]));
for (let k = 0; k < n; k++) classId[k] = blocks[(Math.floor(k / g.nx / 4) * 10 + Math.floor((k % g.nx) / 4)) % 80];
const canopy = { height: new Float32Array(n), cover: new Float32Array(n), valid: new Uint8Array(n) };
for (let k = 0; k < n; k++) {
  canopy.height[k] = pick([U(0, 45), U(0, 3), NaN, -1]);
  canopy.cover[k] = pick([U(0, 1), U(0, 0.3), 1.3, NaN]);
  canopy.valid[k] = rnd() < 0.8 ? 1 : 0;
}
const severity = new Uint8Array(n).map(() => int(0, 2));
const minorityWet = new Uint8Array(n).map(() => (rnd() < 0.15 ? 1 : 0));
const history = F.rasteriseFireHistory(g, parsed.records, T0, { verDate: parsed.verDate });
const mapArrays = (f) => {
  const o = {};
  for (const [k, v] of Object.entries(f)) if (ArrayBuffer.isView(v)) o[k] = desc(v);
  o.sources = f.sources;
  return o;
};
const buildCases = [
  { name: 'all', history: true, canopy: true, severity: true, minorityWet: true, sources: ['Extra source'], t0: T0, droughtFactor: 8.3, kbdi: 70, month: 12, params: null },
  { name: 'bare', history: false, canopy: false, severity: false, minorityWet: false, sources: null, t0: T0, droughtFactor: 5, kbdi: 130, month: 4, params: null },
  { name: 'params', history: true, canopy: true, severity: false, minorityWet: true, sources: null, t0: T0 + YEAR, droughtFactor: 10, kbdi: 20, month: 8, params: { patchiness: 0.3, wrfMin: 2, curingHighElevM: 900, heavyFuelFhsS: 2 } },
];
let edited = null;
const builds = buildCases.map((c) => {
  const f = F.buildFuelMap({
    terrain, derived, classId, t0: c.t0, droughtFactor: c.droughtFactor, kbdi: c.kbdi, month: c.month,
    history: c.history ? history : undefined, canopy: c.canopy ? canopy : null, severity: c.severity ? severity : undefined,
    minorityWet: c.minorityWet ? minorityWet : undefined, sources: c.sources ?? undefined, params: c.params ?? undefined,
  });
  if (c.name === 'all') edited = f;
  const cells = times(Math.ceil(n / 9), (i) => i * 9);
  return {
    ...c,
    map: mapArrays(f),
    cells,
    atCells: cells.map((k) => desc(F.fuelParamsAt(f, k))),
    overridden: cells.slice(0, 40).map((k) => desc(F.fuelParamsInto(f, k, F.makeCellFuelParams(), { curingMax: 77, laiCoverRatioMax: 1.1 }))),
    summaries: times(n, (k) => F.fuelSummary(f, k)).filter((_, k) => k % 4 === 0),
    clone: mapArrays(F.cloneFuelMap(f)),
  };
});
// A map from another producer: only the required arrays, with holes (NaN) that fall back to the class row.
const mockArrays = {};
for (const k of ['surfaceHazard', 'nearSurfaceHazard', 'nearSurfaceHeight', 'elevatedHazard', 'elevatedHeight', 'barkHazard', 'surfaceLoad', 'nearSurfaceLoad', 'elevatedLoad', 'barkLoad', 'canopyHeight', 'canopyCover', 'curing', 'timeSinceFire']) {
  mockArrays[k] = Float32Array.from({ length: 60 }, () => pick([NaN, U(0, 4)]));
}
const mock = { grid: mkGrid(10, 6, 30), type: Uint8Array.from({ length: 60 }, (_, k) => k % 13), lastFireKind: Uint8Array.from({ length: 60 }, () => int(0, 2)), ...mockArrays, sources: [] };
const mockCase = {
  type: full(mock.type), lastFireKind: full(mock.lastFireKind), arrays: full(mockArrays),
  params: times(60, (k) => desc(F.fuelParamsAt(mock, k))), summaries: times(60, (k) => F.fuelSummary(mock, k)),
};

const small = [];
for (let i = 0; i < 200; i++) {
  const cls = F.resolveClass(int(0, 48));
  const month = int(-2, 15);
  const flag = rnd() < 0.5;
  const df = U(0, 10);
  const h = U(0, 40);
  const tpi = U(-20, 60);
  const asp = pick([U(0, 360), NaN]);
  const lg = pick([U(0, 9), 3, 6]);
  small.push({
    classId: cls.classId, month, flag, df, h, tpi, aspect: desc(asp), lg,
    curing: desc(F.curingFor(cls, month, flag, df, F.FUEL_PARAMS)), height: desc(F.canopyHeightEffFor(cls, flag, h, df > 5, F.FUEL_PARAMS)),
    blend: desc(F.faBlendWeight(tpi, asp)), grass: F.grassStateFromLoad(lg), offset: F.classMoistureOffset(cls, h * 5),
  });
}

const brushes = [
  { kind: 'circle', x: 0, y: 0, radius: 200 },
  { kind: 'circle', x: -585, y: -435, radius: 30 },
  { kind: 'circle', x: 400, y: 100, radius: -5 },
  { kind: 'circle', x: 15, y: 15, radius: 0 },
  { kind: 'circle', x: 9000, y: 0, radius: 100 },
  { kind: 'circle', x: 0, y: 0, radius: 1e9 },
  { kind: 'polygon', points: [[-300, -200], [250, -100], [100, 300]] },
  { kind: 'polygon', points: randomRing(100, -50, 300, 9, false, true) },
  { kind: 'polygon', points: [[0, 0], [10, 10]] },
];
const brushCases = brushes.map((b) => ({
  shape: b,
  cells: desc(F.cellsInBrush(g, b)),
  contains: times(30, () => {
    const x = U(-650, 650);
    const y = U(-450, 450);
    return [x, y, F.brushContains(b, x, y)];
  }),
}));

const editList = [
  { surfaceHazardDelta: 1 },
  { nearSurfaceHazardDelta: -0.5, elevatedHazardDelta: 2, barkHazardDelta: -1 },
  { elevatedHeight: 1.7 },
  { setType: 2 },
  { setType: 6, surfaceHazardDelta: 0.25 },
  { setTimeSinceFire: 3 },
  { setTimeSinceFire: -4 },
  { moistureDelta: 12.5 },
  { moistureDelta: -40 },
  { setType: 99, barkHazardDelta: 5 },
  { setType: 0 },
  { surfaceHazardDelta: 1, elevatedHeight: -1 },
  { setType: 4, setTimeSinceFire: 0 },
  { surfaceHazardDelta: NaN, setTimeSinceFire: Infinity },
];
const working = F.cloneFuelMap(edited);
const editCases = editList.map((e, i) => {
  const shape = i % 3 === 2 ? brushes[6] : { kind: 'circle', x: U(-400, 400), y: U(-300, 300), radius: U(30, 350) };
  const edit = { kind: 'fuel', id: 'e' + i, shape, ...e };
  const changed = F.applyFuelEdit(working, edit, edited, history.compact, T0);
  return { edit: full(edit), changed, map: mapArrays(working) };
});
// An edit on the mock map without per-cell values: the delta starts from the class row.
const bare = F.cloneFuelMap(mock);
for (const k of ['surfaceHazard', 'nearSurfaceHazard', 'elevatedHazard', 'barkHazard']) bare[k].fill(NaN);
const bareBase = F.cloneFuelMap(bare);
const emptyCompact = F.emptyHistory(mock.grid).compact;
const bareEdit = { kind: 'fuel', id: 'bare', shape: { kind: 'circle', x: 0, y: 0, radius: 100 }, surfaceHazardDelta: 1, barkHazardDelta: 0.5, moistureDelta: 1 };
const bareChanged = F.applyFuelEdit(bare, bareEdit, bareBase, emptyCompact, T0);

save('raster.json.gz', {
  grid: full(g), polygons, lattices, svtmToClass,
  vegetation: { text: vegetationText, records: vegetation.map((r) => desc({ ...r, rings: r.rings.map((ring) => ring.map((p) => [p[0], p[1]])) })), elevation: full(vegInput), classId: desc(raster.classId), minorityWet: desc(raster.minorityWet) },
  history: { text: historyText, records: parsed.records.map(recordText), verDate: parsed.verDate, skipped: parsed.skipped, at: histories, classId: full(vegClassIds), empty: desc(F.emptyHistory(g)), dates },
});
save('map.json.gz', {
  grid: full(g), elevation: full(fzIn), classId: full(classId), canopy: full(canopy), severity: full(severity), minorityWet: full(minorityWet),
  historyText, t0: T0, builds, mock: mockCase, small, brushes: brushCases, edits: editCases,
  bare: { edit: full(bareEdit), changed: bareChanged, map: mapArrays(bare) },
});
await server.close();
