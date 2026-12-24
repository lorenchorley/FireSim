// The generated cases of the p3 golden. Each case is { f: 'CSharpClass.Method', a: arguments before, r: result, z: arguments after }.
import { FuelType } from '../../../../src/core/types';
import * as common from '../../../../src/fire/models/common';
import * as factors from '../../../../src/fire/models/factors';
import * as fuelRef from '../../../../src/fire/models/fuelRef';
import * as grass from '../../../../src/fire/models/grass';
import * as heath from '../../../../src/fire/models/heath';
import * as kernel from '../../../../src/fire/models/kernel';
import * as modelParams from '../../../../src/fire/models/params';
import * as pine from '../../../../src/fire/models/pine';
import * as shape from '../../../../src/fire/models/shape';
import * as mk2 from '../../../../src/fire/models/vestaMk2';
import * as attribution from '../../../../src/fire/spread/attribution';
import { FuelCache } from '../../../../src/fire/spread/fuelCache';
import * as geometry from '../../../../src/fire/spread/geometry';
import { LevelSetCore } from '../../../../src/fire/spread/levelSet';
import * as math from '../../../../src/fire/spread/math';
import * as spreadParams from '../../../../src/fire/spread/params';
import { StateRegistry } from '../../../../src/fire/spread/stateRegistry';

/* eslint-disable @typescript-eslint/no-explicit-any */
type Any = any;
export const cases: Any[] = [];

let seed = 20261224;
const rnd = (): number => {
  seed = (seed + 0x6d2b79f5) | 0;
  let t = Math.imul(seed ^ (seed >>> 15), 1 | seed);
  t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
  return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
};
/** A number in [lo, hi], sometimes one of the edges, a round value, or 0. */
const num = (lo: number, hi: number): number => {
  const u = rnd();
  if (u < 0.04) return lo;
  if (u < 0.08) return hi;
  if (u < 0.12) return 0;
  const v = lo + rnd() * (hi - lo);
  return u < 0.3 ? Math.round(v) : u < 0.75 ? Math.round(v * 100) / 100 : v;
};
const odd = (lo: number, hi: number): number => (rnd() < 0.05 ? [NaN, Infinity, -Infinity, -0][Math.floor(rnd() * 4)]! : num(lo, hi));
const int = (n: number): number => Math.floor(rnd() * n);
const pick = <T>(xs: readonly T[]): T => xs[int(xs.length)]!;
const bool = (): boolean => rnd() < 0.5;
const copy = (v: Any): Any => {
  if (v === null || typeof v !== 'object') return v;
  if (ArrayBuffer.isView(v)) return Array.from(v as Any);
  if (Array.isArray(v)) return v.map(copy);
  return Object.fromEntries(Object.entries(v).filter(([, x]) => x !== undefined && typeof x !== 'function').map(([k, x]) => [k, copy(x)]));
};
const upper = (s: string): string => s[0]!.toUpperCase() + s.slice(1);

/** Calls mod[name](...args) and records it. `outs` are the indices of the arguments the call writes to. */
function call(cls: string, mod: Any, name: string, args: Any[], outs: number[] = []): Any {
  const before = copy(args);
  const r = mod[name](...args);
  const c: Any = { f: `${cls}.${upper(name)}`, a: before };
  if (r !== undefined) c.r = copy(r);
  if (outs.length) c.z = Object.fromEntries(outs.map((i) => [i, copy(args[i])]));
  cases.push(c);
  return r;
}
const many = (n: number, f: () => void): void => {
  for (let i = 0; i < n; i++) f();
};

const FAMILIES = ['none', 'vesta2', 'grass', 'heath', 'pine'] as const;
const MOIST = ['none', 'forest', 'wetForest', 'heath', 'grass', 'pine'] as const;
const STATES = ['natural', 'grazed', 'eatenOut'] as const;
const BARKS = ['none', 'smooth', 'stringy', 'ribbon', 'mixed'] as const;

const cell = (family: (typeof FAMILIES)[number] = pick(FAMILIES)): Any => ({
  type: int(13), fuelClass: int(60), family, moistureFamily: pick(MOIST),
  surfaceLoad: num(0, 20), nearSurfaceLoad: num(0, 6), elevatedLoad: num(0, 8), barkLoad: num(0, 6), canopyLoad: num(0, 12),
  fhsS: num(0, 4), fhsNs: num(0, 4), fhsEl: num(0, 4), barkHazard: int(5), hNs: num(0, 0.6), hEl: num(0, 4), hO: num(0, 40), hOEff: rnd() < 0.2 ? 0 : num(0, 40),
  cover: num(0, 1), lai: num(0, 4), wrf: rnd() < 0.05 ? 0 : num(1, 6), grassState: pick(STATES), grassWaf: num(0.2, 1.2), curing: num(0, 100),
  underWoodland: bool(), wetSubmodel: bool(), spotting: bool(), barkClass: pick(BARKS), tauF: num(0, 90), receptivity: num(0, 1), cRef: num(0, 1),
  faBlendW: num(0, 1), moistureOffset: num(-3, 3), flags: int(4096), timeSinceFire: rnd() < 0.5 ? NaN : num(0, 80),
});
const headOut = (): Any => kernel.createHeadKernelOut();
const dfArg = (): number | undefined => (rnd() < 0.4 ? undefined : num(0, 10));
const trim = (args: Any[]): Any[] => {
  while (args.length && args[args.length - 1] === undefined) args.pop();
  return args;
};

// ── A5: common, grass, heath, vestaMk2, pine, shape ──
many(60, () => {
  call('Common', common, 'byramIntensity', [num(0, 40), num(0, 8000)]);
  call('Common', common, 'powPos', [odd(-2, 50), num(0.1, 2)]);
  call('Common', common, 'slopeFactor', [odd(-90, 90)]);
  call('Common', common, 'slopeFactorCapped', [odd(30, 50)]);
  call('Common', common, 'wetC1OutOfDomain', [odd(1, 7)]);
  call('Common', common, 'fuelAvailabilityAfdrs', [num(0, 12), false, num(0, 200), num(1, 6)]);
  call('Common', common, 'flameHeightVesta', [odd(-10, 8000), num(0, 4)]);
  call('Common', common, 'flameHeightShrub', [odd(-10, 60000)]);
  call('Common', common, 'flameHeightGrass', [odd(-10, 12000), bool()]);
  call('Common', common, 'byramFlameLength', [odd(-10, 60000)]);
  call('Grass', grass, 'grassPhiM', [num(0, 40), num(0, 40)]);
  call('Grass', grass, 'grassPhiC', [num(0, 100)]);
  call('Grass', grass, 'grassStateFromLoad', [odd(0, 10)]);
  call('Grass', grass, 'grassWindRate', trim([odd(-5, 80), pick(STATES), rnd() < 0.3 ? undefined : bool()]));
  call('Grass', grass, 'grassRos', trim([num(0, 80), num(0, 30), num(0, 100), pick(STATES), num(0.2, 1), rnd() < 0.3 ? undefined : bool()]));
  call('Heath', heath, 'heathWaf', [bool()]);
  call('Heath', heath, 'heathRefitSI', [odd(-5, 80), num(0, 40), num(0, 4), num(0.2, 1)]);
  call('Heath', heath, 'heathRefitRos', [odd(-5, 80), num(0, 70), num(0, 4), num(0.2, 1)]);
  call('Heath', heath, 'heathV1Damping', [num(0, 80), num(0, 40)]);
  call('Heath', heath, 'heathV1Ros', [odd(-5, 80), num(0, 40), num(0, 4), num(0.2, 1)]);
  call('Heath', heath, 'heathRos', [num(0, 80), num(0, 40), num(0, 4), num(0.2, 1), bool()]);
  call('VestaMk2', mk2, 'mk2PhiM', [odd(0, 30)]);
  call('VestaMk2', mk2, 'understoreyHeight', [num(0, 4), num(0, 4)]);
  call('VestaMk2', mk2, 'mk2InRange', [num(0, 80), num(0, 30), num(1, 6)]);
  call('Pine', pine, 'pineLitterMoisture', [num(5, 100), num(-5, 45)]);
  call('Pine', pine, 'pineFoliarMoisture', [num(0, 10)]);
  call('Pine', pine, 'pineCriticalIntensity', [num(0, 12), num(50, 160)]);
  call('Pine', pine, 'pineStandWind', [num(0, 80), num(0, 40)]);
  call('Pine', pine, 'pineActiveCrownRos', [odd(-5, 60), num(0, 30)]);
  call('Pine', pine, 'pineSurfaceFuel', [num(0, 20), num(0, 6), num(0, 8), num(0, 1), num(0, 3)]);
  call('Pine', pine, 'pineCfb', [num(0, 20000), odd(-10, 9000)]);
  call('Shape', shape, 'lbForest', [odd(-5, 80)]);
  call('Shape', shape, 'lbGrass', [odd(-5, 80)]);
  call('Shape', shape, 'lengthToBreadth', [pick(FAMILIES), num(0, 80)]);
  call('Shape', shape, 'ellipseSupport', [num(0, 9), num(-360, 360)]);
  call('Shape', shape, 'ellipseCoefficients', [odd(0, 9), shape.createEllipseCoeffs()], [1]);
  call('Shape', shape, 'ellipseSupportCos', [copy(shape.ellipseCoefficients(num(1, 9), shape.createEllipseCoeffs())), num(-1, 1)]);
});
many(160, () => {
  const u10 = num(0, 90);
  const fl = num(0, 25);
  const wrf = num(0, 6);
  call('VestaMk2', mk2, 'vestaMk2Core', trim([u10, num(0, 30), num(0, 1), fl, num(0, 3), wrf, bool(), mk2.createMk2Out(), rnd() < 0.5 ? undefined : bool()]), [7]);
});
many(80, () => {
  call('Pine', pine, 'pineCore', [num(0, 90), num(0, 30), num(0, 1), num(0, 20), num(0, 6), num(0, 8), num(0, 12), num(0, 3), num(0, 4), num(0, 40), num(1, 6), num(0, 10), bool(), pine.createPineOut()], [13]);
});

// ── A5: kernel, with the default switches and with each other switch ──
const kernelCases = (n: number): void => {
  many(n, () => {
    const family = pick(['vesta2', 'vesta2', 'grass', 'heath', 'pine', 'none'] as const);
    const p = cell(family);
    call('Kernel', kernel, 'headRosKernel', trim([p, odd(-5, 90), num(0, 40), num(0, 1), headOut(), dfArg()]), [4]);
    call('Kernel', kernel, 'intensityKernel', trim([p, odd(-5, 9000), num(0, 1), kernel.createIntensityOut(), dfArg(), rnd() < 0.5 ? undefined : odd(-0.2, 1.5)].map((v, i, all) => (i === 4 && v === undefined && all[5] !== undefined ? 7 : v))), [3]);
  });
};
kernelCases(110);
for (const patch of [{ mk2Mixing: 'normalised' }, { heathModel: 'v1' }, { eatenOutLowWind: 'fbitg' }] as const) {
  modelParams.setFireModelOptions(patch);
  cases.push({ f: 'FireModelOptions.Set', a: [patch] });
  kernelCases(30);
  modelParams.resetFireModelOptions();
  cases.push({ f: 'FireModelOptions.Reset', a: [] });
}
cases.push({ f: 'FireModelParams', r: copy(modelParams.FIRE_MODEL_PARAMS) });
cases.push({ f: 'DefaultFireModelOptions', r: copy(modelParams.getFireModelOptions()) });

// ── A5: the cached kernel ──
{
  const params = Array.from({ length: 60 }, () => cell(pick(['vesta2', 'vesta2', 'vesta2', 'grass', 'pine'] as const)));
  const cache = kernel.buildKernelCache(params);
  cases.push({ f: 'Kernel.BuildKernelCache', a: [copy(params)], r: { fast: copy(cache.fast), fl: copy(cache.fl), lnFl: copy(cache.lnFl), lnHu: copy(cache.lnHu), lnWrf: copy(cache.lnWrf), wrf: copy(cache.wrf), wet: copy(cache.wet) } });
  const calls = params.map((_, k) => {
    const [u, m, fa] = [num(0, 90), num(0, 30), num(0, 1)];
    const o = headOut();
    kernel.headRosKernelCached(cache, k, u, m, fa, o);
    return { k, u, m, fa, out: copy(o) };
  });
  cases.push({ f: 'Kernel.HeadRosKernelCached', a: [copy(params), calls] });
}

// ── A5: fuel reference rows and factors, on a catalogue given as data ──
{
  const layer = (): Any => ({ load: num(0, 12), k: num(0, 1) });
  const types: Any = {};
  for (let t = 0; t < 13; t++) {
    types[t] = {
      id: t, name: `type ${t}`, family: pick(FAMILIES), moistureFamily: pick(MOIST), afdrsType: 'Forest', surface: layer(), nearSurface: layer(),
      elevated: layer(), bark: layer(), canopy: layer(), fhsMax: { surface: num(0, 4), nearSurface: num(0, 4), elevated: num(0, 4) },
      nearSurfaceHeight: num(0, 0.6), elevatedHeight: num(0, 4), canopyHeight: num(0, 40), canopyCover: num(0, 1), lai: num(0, 4), wrf: num(1, 6),
      wetSubmodel: bool(), spotting: bool(), barkClass: pick(BARKS), flameResidence: num(0, 90), receptivity: num(0, 1), moistureRefCanopy: num(0, 1), colour: '#000000',
      ...(bool() ? { grassWaf: num(0.2, 1.2) } : {}), ...(bool() ? { grassStateDefault: pick(STATES) } : {}),
    };
  }
  const classes: Any[] = Array.from({ length: 30 }, (_, id) => ({
    id, name: `class ${id}`, fuelType: int(13),
    overrides: { ...(bool() ? { family: pick(FAMILIES) } : {}), ...(bool() ? { moistureFamily: pick(MOIST) } : {}), ...(bool() ? { wrf: num(1, 6) } : {}), ...(bool() ? { spotting: bool() } : {}), ...(rnd() < 0.3 ? { grassStateDefault: pick(STATES) } : {}) },
    ...(rnd() < 0.3 ? { curingOffset: num(-20, 0) } : {}), ...(rnd() < 0.3 ? { grassState: pick(STATES) } : {}),
  }));
  fuelRef.registerFuelCatalogue(types, classes);
  cases.push({ f: 'FuelRef.RegisterFuelCatalogue', a: [copy(types), copy(classes)] });
  for (let t = 0; t < 14; t++) {
    call('FuelRef', fuelRef, 'fuelRow', [t]);
    call('FuelRef', fuelRef, 'genericCellParams', [t]);
    call('FuelRef', fuelRef, 'cellParamsFromRow', [t % 13, copy(fuelRef.fuelRow(t as FuelType)), bool()]);
  }
  for (let id = -1; id < 32; id++) call('FuelRef', fuelRef, 'classOverrides', [id < 0 ? undefined : id].filter((v) => v !== undefined));
  many(60, () => {
    const c = rnd() < 0.2 ? [] : [int(32)];
    call('FuelRef', fuelRef, 'familyOf', [int(13), ...c]);
    call('FuelRef', fuelRef, 'moistureFamilyOf', [int(13), ...c]);
    call('FuelRef', fuelRef, 'grassWafFor', [bool() ? FuelType.GrassyWoodland : int(13), num(0, 1)]);
  });
  many(60, () => {
    const generic = rnd() < 0.3 ? cell() : undefined;
    const df = generic === undefined ? dfArg() : num(0, 10);
    call('Factors', factors, 'referenceFactors', trim([cell(), num(0, 80), num(0, 30), num(0, 1), factors.createReferenceFactorsOut(), df, generic]), [4]);
  });
  fuelRef.registerFuelCatalogue(null as Any);
  cases.push({ f: 'FuelRef.RegisterFuelCatalogue', a: [null] });
}

// ── A5: spread mathematics ──
const HY = spreadParams.SPREAD_PARAMS;
many(120, () => {
  const h = math.createHybridOut();
  const [r0, rw] = [num(1, 200), num(0, 4000)];
  const w = rnd() < 0.1 ? [0, 0] : [Math.sin(num(0, 6.3)), Math.cos(num(0, 6.3))];
  call('SpreadMath', math, 'hybridHead', [r0, rw, num(-1, 1), num(-1, 1), w[0], w[1], h], [6]);
  call('SpreadMath', math, 'gullySteer', [copy(h), num(0, 1), odd(0, 360), num(0, 45)], [0]);
  call('SpreadMath', math, 'finishHybrid', [rw, num(-1, 1), num(-1, 1), copy(h)], [3]);
  call('SpreadMath', math, 'hybridHeadDeg', [r0, rw, num(0, 45), rnd() < 0.1 ? NaN : num(0, 360), rnd() < 0.2 ? null : num(0, 360)]);
  const e = math.createEllipseSpeedsOut();
  call('SpreadMath', math, 'ellipseSpeeds', [num(0, 20000), num(1, 2.5), num(0.1, 1), rw, r0, num(-40, 40), num(-40, 40), num(0.5, 8), bool() ? 15000 : Infinity, e], [9]);
  call('SpreadMath', math, 'offsetEllipseSpeed', [e.rH, e.rB, e.rF, num(-1, 1)]);
});
many(60, () => {
  call('SpreadMath', math, 'azimuthOf', [num(-10, 10), num(-10, 10)]);
  call('SpreadMath', math, 'angleBetweenDeg', [odd(-720, 720), num(-720, 720)]);
  call('SpreadMath', math, 'cflBoundDt', trim([num(0, 6), num(-1, 1), num(-1, 1), num(5, 60), rnd() < 0.5 ? undefined : num(0, 0.4)]));
  call('SpreadMath', math, 'cflBoundDt', [num(0, 6), num(-1, 1), num(-1, 1), num(5, 60), num(0, 0.4), num(0.1, 1), num(5, 60)]);
  call('SpreadMath', math, 'logisticS', [num(0, 40), num(10, 30), num(0.5, 10)]);
  call('SpreadMath', math, 'alignmentWeight', [num(0, 180), num(0, 60)]);
  call('SpreadMath', math, 'attachmentScore', [num(-10, 45), num(0, 1), num(0, 1)]);
  call('SpreadMath', math, 'amplifierGain', trim([num(0, 1), num(0, 1), num(0, 1), rnd() < 0.5 ? undefined : num(1, 3)]));
  call('SpreadMath', math, 'relaxEngagement', trim([num(0, 1), num(0, 1), num(-5, 300), rnd() < 0.5 ? undefined : num(1, 300)]));
  call('SpreadMath', math, 'buildFraction', trim([odd(-60, 3000), rnd() < 0.5 ? undefined : bool()]));
  call('SpreadMath', math, 'lineIgnitionOrigin', [num(0, 1000), num(-10, 1500)]);
  call('SpreadMath', math, 'leeAlignment', [rnd() < 0.1 ? NaN : num(0, 360), num(0, 360)]);
  call('SpreadMath', math, 'vlsScore', [num(0, 45), num(-1, 1), odd(0, 12), num(0, 1), odd(0, 20)]);
  call('SpreadMath', math, 'leeSeparation', [num(0, 45), num(-1, 1), odd(0, 12), bool()]);
  call('SpreadMath', math, 'vlsLateralRate', [num(0, 1), num(0, 4000), num(600, 900)]);
  call('SpreadMath', math, 'junctionGeometric', [num(1, 180)]);
  call('SpreadMath', math, 'junctionBoost', [odd(-5, 180)]);
  call('SpreadMath', math, 'breachProbability', [num(0, 20000), num(0, 30), bool()]);
  call('SpreadMath', math, 'byramConvectiveNumber', [odd(-10, 40000), num(-5, 15), num(0, 3), num(0.9, 1.3), num(0, 45)]);
});
void HY;

// ── A5/A6: attribution ──
many(200, () => {
  const a: Any = attribution.createAttributionInput();
  a.seeded = rnd() < 0.05;
  if (rnd() < 0.2) [a.vlsTerm, a.ros] = [num(0, 1), num(0, 1)];
  if (rnd() < 0.2) a.junction = num(1, 1.6);
  if (rnd() < 0.2) a.gain = num(1, 1.6);
  if (rnd() < 0.2) a.direction = num(0, 1);
  if (rnd() < 0.2) a.fireWindShare = num(0, 0.6);
  a.wind = rnd() < 0.1 ? 1 : num(0.5, 30);
  a.slope = rnd() < 0.3 ? 1 : num(0.5, 16);
  a.moisture = num(0.5, 3);
  a.fuel = rnd() < 0.1 ? pick([0, Infinity]) : num(0.1, 4);
  call('Attribution', attribution, 'attributeDriver', [a]);
});

// ── A6: spread parameters ──
cases.push({ f: 'SpreadParams.Resolve', a: [], r: copy(spreadParams.SPREAD_PARAMS) });
for (const gMax of [2, 0.5, 99, NaN, Infinity, -Infinity, 1, 3]) {
  const patch = { attachment: { gMax }, levelSet: { nu: num(0, 0.4), reinitEvery: 1 + int(20) } };
  cases.push({ f: 'SpreadParams.Resolve', a: [copy(patch)], r: copy(spreadParams.resolveSpreadParams(patch as Any)) });
}

// ── A6: geometry ──
many(80, () => {
  const pts = Array.from({ length: 1 + int(6) }, () => [num(-100, 100), num(-100, 100)] as [number, number]);
  const [x, y] = [num(-150, 150), num(-150, 150)];
  call('Geometry', geometry, 'distToSegment', [x, y, num(-99, 99), num(-99, 99), num(-99, 99), num(-99, 99)]);
  call('Geometry', geometry, 'distToPolyline', [x, y, pts]);
  call('Geometry', geometry, 'pointInPolygon', [x, y, pts]);
  call('Geometry', geometry, 'signedDistToPolygon', [x, y, pts]);
  call('Geometry', geometry, 'polylineLength', trim([pts, rnd() < 0.3 ? undefined : bool()]));
});
many(40, () => {
  const [nx, ny, h] = [1 + int(16), 1 + int(16), num(1, 40) || 30];
  const density = pick([0, 0.02, 0.1, 0.5]);
  const mask = Array.from({ length: nx * ny }, () => (rnd() < density ? 1 : 0));
  const out = new Float32Array(nx * ny);
  new geometry.DistanceTransform(nx, ny).compute((k) => mask[k] === 1, h, out);
  cases.push({ f: 'DistanceTransform.Compute', a: [nx, ny, mask, h], r: copy(out) });
});
many(40, () => {
  const [nx, ny] = [1 + int(14), 1 + int(14)];
  const mask = Array.from({ length: nx * ny }, () => (rnd() < 0.55 ? 1 : 0));
  const cells = Int32Array.from(Array.from({ length: nx * ny }, (_, k) => k).filter(() => rnd() < 0.7));
  const labels = new Int32Array(nx * ny);
  const n = geometry.labelComponents4(nx, ny, cells, cells.length, (k) => mask[k] === 1, labels, new Int32Array(nx * ny));
  cases.push({ f: 'Geometry.LabelComponents4', a: [nx, ny, copy(cells), mask], r: n, z: { labels: copy(labels) } });
});

// ── A6: fuel cache (fuelParamsInto replaced by data, see make.mjs) ──
{
  const [nx, ny] = [12, 10];
  const params = Array.from({ length: nx * ny }, () => cell());
  for (const p of params) {
    p.coverFromChm = false;
    if (rnd() < 0.5) p.surfaceLoad = num(0, 1);
    if (rnd() < 0.5) p.nearSurfaceLoad = num(0, 0.3);
  }
  const fc: Any = new FuelCache({ grid: { nx, ny }, params } as Any);
  const arrays = Object.fromEntries(
    ['type', 'fuelClass', 'family', 'moistureFamily', 'grassState', 'barkClass', 'bits', 'flags', 'surfaceLoad', 'nearSurfaceLoad', 'elevatedLoad', 'canopyLoad', 'fhsS', 'fhsEl', 'barkHazard', 'hEl', 'hO', 'hOEff', 'cover', 'wrf', 'grassWaf', 'curing', 'tauF', 'receptivity', 'spreadable'].map((n) => [n, copy(fc[n])]),
  );
  const loaded = params.map((_, k) => copy(fc.load(k, cell('none'))));
  const before = cell('none');
  cases.push({ f: 'FuelCache', a: [nx * ny, copy(params), before], r: arrays, z: { loaded: params.map((_, k) => copy(fc.load(k, { ...before }))) } });
  void loaded;
}

// ── A6: state registry ──
many(10, () => {
  const n = 1 + int(60);
  const make = (): Any => ({
    a: Float32Array.from({ length: n }, () => num(-5, 5)), b: Float64Array.from({ length: n }, () => num(-5, 5)),
    c: Int32Array.from({ length: n }, () => int(100) - 50), d: Uint8Array.from({ length: n }, () => int(256)), e: Uint16Array.from({ length: n }, () => int(65536)),
  });
  const s = make();
  const reg = new StateRegistry();
  reg.touched('a', s.a, -1);
  reg.full('b', s.b);
  reg.touched('c', s.c, 7);
  reg.touched('d', s.d, 255);
  reg.full('e', s.e);
  const before = copy(s);
  const flags = Uint8Array.from({ length: n }, () => (rnd() < 0.4 ? 1 : 0));
  const packed = reg.pack(flags);
  const later = make();
  for (const k of Object.keys(s)) s[k].set(later[k]);
  const restored = new Uint8Array(n).fill(1);
  reg.unpack(packed, restored);
  cases.push({ f: 'StateRegistry', a: [before, copy(flags), copy(later)], r: { touched: copy(packed.touched), arrays: copy(packed.arrays) }, z: { restored: copy(restored), after: copy(s) } });
});

// ── A6: level set, the parts outside the kernel and whole sequences without hooks ──
many(14, () => {
  const grid = { nx: 8 + int(10), ny: 8 + int(10), cellSize: pick([10, 20, 30]), x0: 0, y0: 0, origin: { lat: 0, lon: 0 } };
  const patch = bool() ? {} : { reinitEvery: 1 + int(4), burntExtension: bool(), sweepIterations: 1 + int(2) };
  const ls = new LevelSetCore(grid as Any, { ...spreadParams.SPREAD_PARAMS.levelSet, ...patch });
  ls.lazy = false;
  const n = grid.nx * grid.ny;
  const ops: Any[] = [];
  const speeds: Any = { sA2: [], sB2: [], sC: [], sEx: [], sEy: [], sVls: [], sJun: [], sTx: [], sTy: [], sBurnt: [] };
  for (let k = 0; k < n; k++) {
    const az = num(0, 6.3);
    const moving = rnd() > 0.1;
    ls.sA2[k] = moving ? num(0, 2) : 0;
    ls.sB2[k] = moving ? num(0, 1) : 0;
    ls.sC[k] = num(0, 1);
    ls.sEx[k] = Math.sin(az);
    ls.sEy[k] = Math.cos(az);
    ls.sVls[k] = moving && rnd() < 0.15 ? num(0, 2) : 0;
    ls.sJun[k] = rnd() < 0.1 ? num(1, 4) : 1;
    ls.sTx[k] = Math.cos(az * 2);
    ls.sTy[k] = Math.sin(az * 2);
    ls.sBurnt[k] = rnd() < 0.2 ? num(0, 1) : 0;
    ls.prepStamp[k] = ls.stamp;
    for (const key of Object.keys(speeds)) speeds[key].push((ls as Any)[key][k]);
  }
  const lower = (count: number): void => {
    for (let q = 0; q < count; q++) {
      const k = int(n);
      const v = num(-400, 400);
      ops.push({ op: 'lowerPhi', k, v, r: ls.lowerPhi(k, v) });
    }
    ls.commitInserts();
    ops.push({ op: 'commit' });
  };
  lower(1 + int(4));
  let t = 0;
  for (let q = 0; q < 25; q++) {
    const u = rnd();
    if (u < 0.1) lower(1 + int(3));
    else if (u < 0.15) {
      const k = int(n);
      const v = num(-200, 200);
      ls.setPhi(k, v);
      ops.push({ op: 'setPhi', k, v });
    } else if (u < 0.2) {
      ls.reinit();
      ops.push({ op: 'reinit' });
    } else if (u < 0.25) {
      const cells = copy(ls.band.slice(0, ls.bandCount)).filter(() => rnd() < 0.8);
      ls.setBand(Int32Array.from(cells), cells.length);
      ops.push({ op: 'setBand', cells });
    } else if (u < 0.3) {
      ops.push({ op: 'bound', r: ls.bound() });
    } else {
      const dtMax = num(1, 60);
      const r = ls.advance(t, dtMax);
      ops.push({ op: 'advance', t, dtMax, r });
      t += r;
    }
  }
  cases.push({
    f: 'LevelSetCore', a: [{ nx: grid.nx, ny: grid.ny, cellSize: grid.cellSize, x0: 0, y0: 0 }, patch, speeds, ops],
    r: { phi: copy(ls.phi), phiS: copy(ls.phiS), band: copy(ls.band.slice(0, ls.bandCount)), inBand: copy(ls.inBand), touched: copy(ls.touched), sBurnt: copy(ls.sBurnt), subCount: ls.subCount, lastBound: ls.lastBound },
  });
});
