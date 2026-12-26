// Made-up situations for the comparison: random worlds run through the engine (recorded by setup.ts) and random inputs
// through the pure functions. Seeded: the same file at every run.
import { describe, expect, it } from 'vitest';
import { InsightEngine } from '../../../src/explain/engine';
import * as text from '../../../src/explain/text';
import { refugeCheck, toblerKmh, walkingSpeedKmh } from '../../../src/explain/safety';
import { localFuelSummary } from '../../../src/explain/explainCell';
import { TestWorld } from '../../../src/explain/testing/simState';
import { BurnState, FuelType, Landform } from '../../../src/core/types';
import { wrapDeg } from '../../../src/core/units';
import { write } from './record';

let state = 0x5f3759df;
const rnd = (): number => {
  state = (state + 0x6d2b79f5) | 0;
  let t = Math.imul(state ^ (state >>> 15), 1 | state);
  t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
  return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
};
const range = (a: number, b: number): number => a + (b - a) * rnd();
const int = (a: number, b: number): number => Math.floor(range(a, b + 1));
const chance = (p: number): boolean => rnd() < p;
const pick = <T>(xs: readonly T[]): T => xs[Math.min(xs.length - 1, Math.floor(rnd() * xs.length))]!;
const tan = (d: number): number => Math.tan((d * Math.PI) / 180);

const WORLDS = Number(process.env.FS_FUZZ_WORLDS ?? 120);
const FIRED = new Map<string, number>();
function surface(): (x: number, y: number) => number {
  const az = range(0, 2 * Math.PI);
  const ux = Math.sin(az);
  const uy = Math.cos(az);
  const s = tan(range(2, 34));
  const off = range(-600, 600);
  const along = (x: number, y: number): number => x * ux + y * uy - off;
  switch (int(0, 7)) {
    case 0:
      return () => 600;
    case 1:
      return (x, y) => 600 + s * along(x, y);
    case 2:
      return (x, y) => 600 + s * Math.abs(along(x, y));
    case 3: {
      const h = range(60, 500);
      const w = range(150, 700);
      return (x, y) => 600 + h * Math.exp(-((along(x, y) / w) ** 2));
    }
    case 4: {
      const h = range(100, 400);
      return (x, y) => 600 + h * (1 - Math.exp(-((x / 500) ** 2))) * Math.exp(-((y / 900) ** 2)) + h * Math.exp(-((y / 500) ** 2)) * ((x / 900) ** 2);
    }
    case 5: {
      const bumps = Array.from({ length: int(3, 9) }, () => ({ x: range(-1200, 1200), y: range(-1200, 1200), h: range(-200, 350), w: range(150, 600) }));
      return (x, y) => bumps.reduce((z, b) => z + b.h * Math.exp(-(((x - b.x) / b.w) ** 2) - ((y - b.y) / b.w) ** 2), 700);
    }
    case 6: {
      const h = range(40, 250);
      return (x, y) => 600 + (along(x, y) > 0 ? h : 0) + 0.05 * along(x, y);
    }
    default: {
      const s2 = tan(range(5, 25));
      return (x, y) => 600 + s2 * Math.abs(x) + 0.08 * y;
    }
  }
}

function paint(w: TestWorld): void {
  const g = w.grid;
  const N = w.N;
  const half = (g.nx * g.cellSize) / 2;
  const patch = (fn: (k: number) => void): void => {
    const cx = range(-half, half) * 0.8;
    const cy = range(-half, half) * 0.8;
    const r = range(60, 500);
    w.cells((_k, x, y) => Math.hypot(x - cx, y - cy) <= r).forEach(fn);
  };
  const fuel = w.fuel;
  for (let i = int(0, 6); i > 0; i--) {
    const type = pick([FuelType.NonFuel, FuelType.Water, FuelType.Grassland, FuelType.GrassyWoodland, FuelType.DryForestShrubby, FuelType.DryForestGrassy, FuelType.WetForest, FuelType.Rainforest, FuelType.Heath, FuelType.PinePlantation, FuelType.Urban]);
    const bark = range(0, 4);
    const canopy = range(0, 40);
    patch((k) => {
      fuel.type[k] = type;
      fuel.barkHazard[k] = bark;
      fuel.canopyHeight[k] = canopy;
      if (type === FuelType.NonFuel || type === FuelType.Water) w.view.fire.burnState[k] = BurnState.NonFlammable;
    });
  }
  for (let i = int(0, 3); i > 0; i--) {
    const years = range(0, 8);
    const kind = int(0, 2);
    patch((k) => {
      fuel.timeSinceFire[k] = years;
      fuel.lastFireKind[k] = kind;
    });
  }
  if (chance(0.4)) {
    fuel.breakWidth = new Float32Array(N);
    const x0 = range(-half / 2, half / 2);
    const width = range(3, 40);
    w.cells((_k, x) => Math.abs(x - x0) <= 20).forEach((k) => (fuel.breakWidth![k] = width));
  }
  if (chance(0.5)) {
    const surfaceHazard = range(1, 4);
    patch((k) => {
      fuel.surfaceHazard[k] = surfaceHazard;
      fuel.elevatedHazard[k] = range(0, 4);
      fuel.elevatedHeight[k] = range(0, 3);
      fuel.surfaceLoad[k] = range(0, 30);
      fuel.canopyCover[k] = range(0, 90);
    });
  }
  const f = w.features;
  for (let i = int(0, 4); i > 0; i--) {
    const what = int(0, 5);
    const trench = range(0, 1);
    const axis = range(0, 360);
    const base = int(0, N - 1);
    patch((k) => {
      if (what === 0) {
        f.trench[k] = trench;
        f.gullyAxis[k] = axis;
        f.gullyBase[k] = base;
        f.drainage[k] = 1;
      } else if (what === 1) f.saddle[k] = 1;
      else if (what === 2) f.narrowValley[k] = 1;
      else if (what === 3) f.cliff[k] = 1;
      else if (what === 4) f.ridge[k] = 1;
      else w.terrain.landform[k] = pick([Landform.Ridge, Landform.Spur, Landform.Saddle, Landform.Peak, Landform.Cliff]);
    });
  }
  const aux = w.view.aux;
  for (let i = int(0, 4); i > 0; i--) {
    const v = range(0, 1);
    const which = int(0, 5);
    patch((k) => {
      if (which === 0) aux.vls[k] = v;
      else if (which === 1) aux.junction[k] = 1 + v * 2;
      else if (which === 2) w.view.surfaceHeatFlux[k] = v * 80000;
      else if (which === 3) aux.build[k] = 1 + v;
      else if (which === 4) w.view.moisture[k] = 2 + v * 28;
      else w.view.moistureAnomaly[k] = v * 6 - 3;
    });
  }
}

function weatherWalk(w: TestWorld): void {
  const hours = w.view.series.hours;
  let t = w.view.weather.temperature;
  let rh = w.view.weather.relativeHumidity;
  let spd = w.view.weather.windSpeed10;
  let dir = w.view.weather.windDir10;
  const jumpy = range(0, 0.08);
  const rainy = chance(0.25);
  const levels = chance(0.5);
  for (let i = 0; i < hours.length; i++) {
    const h = hours[i]!;
    const lmst = ((h.time / 3.6e6 + 10) % 24 + 24) % 24;
    t = Math.max(-2, Math.min(46, t + range(-1, 1)));
    rh = Math.max(3, Math.min(100, rh + range(-5, 5)));
    spd = Math.max(0, Math.min(22, spd + range(-1, 1)));
    dir = wrapDeg(dir + range(-12, 12));
    if (chance(jumpy)) {
      dir = wrapDeg(dir + range(60, 200) * (chance(0.5) ? 1 : -1));
      spd = range(3, 18);
    }
    h.temperature = t + 6 * Math.sin(((lmst - 9) / 24) * 2 * Math.PI);
    h.relativeHumidity = Math.max(2, Math.min(100, rh - 15 * Math.sin(((lmst - 9) / 24) * 2 * Math.PI)));
    h.windSpeed10 = spd;
    h.windDir10 = dir;
    h.windGust10 = chance(0.5) ? spd * range(1.1, 2) : undefined;
    h.cloudCover = chance(0.9) ? range(0, 100) : undefined;
    h.precipitation = rainy && chance(0.08) ? range(0, 12) : 0;
    h.boundaryLayerHeight = chance(0.5) ? range(100, 4000) : undefined;
    h.pressureLevels = levels
      ? [925, 850, 700, 500].map((hPa, n) => {
          const temperature = h.temperature - [6, 12, 24, 40][n]! + range(-6, 6);
          return { hPa, height: [800, 1500, 3100, 5700][n]!, temperature, relativeHumidity: range(3, 95), windSpeed: range(0, 35), windDir: range(0, 360) };
        })
      : undefined;
  }
}

function world(): TestWorld {
  const startMs = Date.UTC(2025, int(0, 11), int(1, 28), int(0, 23), int(0, 59));
  const w = new TestWorld({
    extentM: pick([1830, 3030, 3030]),
    elevation: surface(),
    fuelType: pick([FuelType.DryForestShrubby, FuelType.DryForestShrubby, FuelType.Grassland, FuelType.Heath, FuelType.WetForest, FuelType.PinePlantation, FuelType.SnowGumWoodland, FuelType.AlpineHeathGrass]),
    windSpeed: chance(0.15) ? range(0, 1.5) : range(1.5, 18),
    windDir: chance(0.3) ? pick([0, 45, 90, 180, 270, 315, 360]) : range(0, 360),
    moisture: range(2.5, 25),
    temperature: range(5, 44),
    rh: range(4, 98),
    cloud: range(0, 100),
    startMs,
    droughtFactor: chance(0.5) ? range(7, 10) : range(0, 10),
    kbdi: range(0, 200),
  });
  weatherWalk(w);
  if (chance(0.15)) w.view.series.timezone = pick(['Australia/Perth', 'Australia/Adelaide', 'Australia/Brisbane', 'Australia/Hobart', 'Australia/Darwin', 'Australia/Melbourne']);
  if (chance(0.3)) w.view.series.sourceElevation = range(0, 1500);
  w.view.series.upperAirSource = pick([undefined, 'model', 'preset', 'synthetic'] as const);
  paint(w);
  w.factors = { base: range(0.001, 0.05), wind: range(1, 30), moisture: range(0.3, 4), fuel: range(0.3, 2), slope: range(0.3, 8), terrain: range(0.8, 2), build: range(1, 2), fireWindShare: range(0, 0.6), direction: 1 };
  if (chance(0.5))
    w.evaluation = {
      intensity: range(0, 60000),
      flameHeight: range(0, 25),
      phase: int(0, 3),
      driver: int(0, 5),
      validated: chance(0.7),
      rH: range(0, 2),
      headDir: range(0, 360),
    };
  return w;
}

function ignite(w: TestWorld): void {
  const g = w.grid;
  const half = (g.nx * g.cellSize) / 2;
  const o = () => ({ ros: chance(0.3) ? range(0.3, 3) : range(0.002, 0.3), intensity: chance(0.3) ? range(4000, 60000) : range(50, 4000), flameHeight: range(0.2, 18), t: range(0, 60) });
  if (chance(0.55)) w.igniteDisc(range(-half, half) * 0.5, range(-half, half) * 0.5, range(60, half * 0.5), { ...o(), driver: int(0, 5) });
  if (chance(0.6)) {
    const cx = range(-half, half) * 0.6;
    const cy = range(-half, half) * 0.6;
    const to = chance(0.5) ? wrapDeg(w.view.weather.windDir10 + 180) : range(0, 360);
    const px = Math.sin(((to + 90) * Math.PI) / 180);
    const py = Math.cos(((to + 90) * Math.PI) / 180);
    const L = range(100, half);
    w.igniteLine(cx - px * L, cy - py * L, cx + px * L, cy + py * L, to, { ...o(), direction: range(0.1, 1) });
  }
}

/** What changes from one cycle to the next. */
function evolve(w: TestWorld, time: number): void {
  const s = w.view;
  const g = w.grid;
  const half = (g.nx * g.cellSize) / 2;
  const hours = s.series.hours;
  const ms = w.startMs + time * 1000;
  const at = hours.find((h) => h.time >= ms) ?? hours[hours.length - 1]!;
  if (chance(0.4)) w.setWind(chance(0.2) ? at.windSpeed10 * range(0.2, 2) : at.windSpeed10, chance(0.2) ? range(0, 360) : at.windDir10, { bg: chance(0.9), weather: false });
  Object.assign(s.weather, { ...at, time: ms });
  s.cloudFrac = (at.cloudCover ?? 20) / 100;
  if (chance(0.3)) ignite(w);
  if (chance(0.25)) {
    const n = s.night;
    n.gate = range(0, 1);
    n.dTheta = range(0, 8);
    n.dThetaAtSunrise = range(0, 8);
    n.dThetaMax = range(3, 9);
    n.hInv = range(50, 400);
    n.tSunrise = chance(0.5) ? ms - range(-2, 14) * 3.6e6 : null;
    n.tBreak = chance(0.5) ? ms + range(-1, 3) * 3.6e6 : null;
    n.sn = range(0, 1);
  }
  if (chance(0.3)) {
    const d = s.atmosDiag;
    d.cHaines = chance(0.6) ? range(0, 13) : null;
    d.pft = chance(0.5) ? range(0, 400) : null;
    d.frH = chance(0.7) ? range(0, 3) : NaN;
    d.plumeTopASL = chance(0.6) ? range(800, 9000) : NaN;
    d.plumeLclASL = chance(0.6) ? range(800, 6000) : NaN;
    d.firePowerMW = range(0, 40000);
    d.upperAirSource = pick(['model', 'preset', 'synthetic', 'none'] as const);
    d.inversion = { present: chance(0.5), dTheta: range(0, 8), topASL: range(600, 2500), mixedLayerTopAGL: range(0, 3000), breakEta: chance(0.5) ? ms + range(0, 4) * 3.6e6 : null };
    s.atmosDiag.uRidgeMedian = range(0, 20);
    if (chance(0.5)) d.fireInfluence.fill(range(0, 1));
  }
  if (chance(0.3)) {
    const u = range(-8, 8);
    const v = range(-8, 8);
    const cx = range(-half, half) * 0.5;
    const cy = range(-half, half) * 0.5;
    w.cells((_k, x, y) => Math.hypot(x - cx, y - cy) <= 400).forEach((k) => {
      s.fireIndU[k] = u;
      s.fireIndV[k] = v;
      s.windU[k] = s.windBgU[k]! + u;
      s.windV[k] = s.windBgV[k]! + v;
      s.slopeFlowS[k] = range(-3, 3);
      s.airT[k] = range(0, 45);
      s.airRH[k] = range(3, 100);
    });
  }
  for (let i = chance(0.35) ? int(1, 12) : 0; i > 0; i--) {
    const x = range(-half, half);
    const y = range(-half, half);
    const distance = range(20, 6000);
    s.spotFires.push({
      id: s.spotFires.length + 1,
      x,
      y,
      time,
      distance,
      travel: distance * range(1, 1.3),
      sourceX: chance(0.8) ? x + range(-800, 800) : undefined,
      sourceY: chance(0.8) ? y + range(-800, 800) : undefined,
      emberClass: pick([undefined, 'flake', 'ribbon', 'leaf', 'twig', 'heavy'] as const),
      maxHeightAGL: chance(0.6) ? range(5, 2000) : undefined,
      flightTime: chance(0.6) ? range(5, 900) : undefined,
      landingMoisture: chance(0.6) ? range(3, 20) : undefined,
      leeEddy: chance(0.2) ? true : undefined,
      ridgeDrop: chance(0.2) ? range(0, 300) : undefined,
    });
  }
  if (chance(0.3)) {
    const e = s.emberStats;
    e.maxIgnitableDistance10min = range(0, 5000);
    e.landings10min = int(0, 200);
    e.ignitions10min = int(0, 30);
    e.ignitionCapableShare = range(0, 1);
    for (let i = 0; i < 30; i++) e.beyondEdgeHistogram[i] = chance(0.1) ? int(1, 20) : 0;
  }
  if (chance(0.2)) s.aux.debris = Array.from({ length: int(1, 4) }, () => ({ path: Float32Array.from([range(-half, half), range(-half, half), range(-half, half), range(-half, half), range(-half, half), range(-half, half)]), t: time - range(0, 900) }));
  if (chance(0.15)) s.tier = pick(['fast', 'standard', 'high'] as const);
  if (chance(0.1)) {
    s.windOverrideFromMs = ms + range(-1, 2) * 3.6e6;
    s.windUserChanges = chance(0.6) ? [{ id: `u${int(1, 99)}`, time: s.windOverrideFromMs, fromDir: range(0, 360), toDir: range(0, 360), preSpeed: range(0, 15), postSpeed: range(0, 15) }] : undefined;
  }
  if (chance(0.1)) s.droughtFactor = range(0, 10);
}

describe('fuzz: random worlds', () => {
  it('runs the engine over made-up situations', () => {
    for (let n = 0; n < WORLDS; n++) {
      const w = world();
      const eng = new InsightEngine(w.terrain, w.derived, w.fuel, w.features, chance(0.8) ? { startTime: w.startMs, fbiFuelType: pick([FuelType.DryForestShrubby, FuelType.DryForestShrubby, FuelType.Grassland, FuelType.PinePlantation]) } : {});
      const g = w.grid;
      const half = (g.nx * g.cellSize) / 2;
      let time = chance(0.7) ? 60 : range(0, 12) * 3600;
      w.setTime(time);
      if (chance(0.6)) eng.forecastInsights(w.view.series, w.startMs, range(1, 30) * 3600, w.terrain.grid.origin.lon);
      ignite(w);
      let saved: unknown = null;
      const cycles = int(4, 9);
      for (let c = 0; c < cycles; c++) {
        w.setTime(time);
        evolve(w, time);
        for (const i of eng.update(w.view)) FIRED.set(i.kind, (FIRED.get(i.kind) ?? 0) + 1);
        for (let q = 0; q < 2; q++) {
          const front = w.view.aux.front;
          const k = front.length && chance(0.6) ? pick(Array.from(front)) : -1;
          eng.explainAt(k >= 0 ? w.x(k) : range(-half, half) * 1.05, k >= 0 ? w.y(k) : range(-half, half) * 1.05, w.view);
        }
        if (c === 2 && chance(0.2)) saved = eng.checkpoint();
        if (c === 4 && saved) eng.restore(saved as never);
        if (chance(0.05)) {
          const k = int(0, w.N - 1);
          w.fuel.timeSinceFire.fill(1, k, k + 200);
          eng.refreshFuel();
        }
        time += chance(0.8) ? 60 : chance(0.5) ? range(10, 59) : range(600, 7200);
      }
    }
    console.log('cards by kind', JSON.stringify(Object.fromEntries([...FIRED].sort())));
  });
});

describe('fuzz: pure functions', () => {
  it('records text helpers and safety functions', () => {
    const special = [0, -0, 0.5, -0.5, 1, 1.5, 2.5, 0.05, 0.15, 0.25, 0.35, 0.45, 0.95, 1.05, 9.95, 10, 99.5, 999, 1000, 1005, 1049.999, 1050, 59.5, 60, 3599, 3600, 5400, 1e-9, 1e7, 1e21, 1e22, NaN, Infinity, -Infinity];
    const inputs = [...special];
    for (let i = 0; i < 3000; i++) {
      const m = 10 ** int(-3, 6);
      inputs.push(chance(0.3) ? int(-5, 2000) / pick([2, 4, 10, 20, 100]) : range(-1, 1) * m);
    }
    const one = ['int', 'short', 'times', 'kmh', 'km', 'rate', 'duration', 'windName', 'facing', 'steep', 'subgrid', 'slopeFactorText', 'kataburn', 'compassWord'] as const;
    for (const fn of one) {
      const f = (text as unknown as Record<string, (v: number) => unknown>)[fn]!;
      write({ op: 'pure', fn, args: inputs, out: inputs.map((v) => f(v)) });
    }
    const zones = ['Australia/Sydney', 'Australia/Melbourne', 'Australia/Brisbane', 'Australia/Adelaide', 'Australia/Perth', 'Australia/Darwin', 'Australia/Hobart', 'Australia/Canberra', 'Australia/Lord_Howe', 'UTC', 'Europe/Paris', 'Nowhere/City'];
    const times: number[] = [];
    for (let i = 0; i < 1500; i++) times.push(Date.UTC(int(1996, 2035), int(0, 11), int(1, 31), int(0, 23), int(0, 59), int(0, 59), int(0, 999)));
    for (let h = 0; h < 48; h++) times.push(Date.UTC(2025, 3, 5, h, 0), Date.UTC(2025, 9, 4, h, 30));
    for (const zone of zones) write({ op: 'pure', fn: 'clock', zone, args: times, out: times.map((t) => text.clock(t, zone)) });
    const q: number[][] = [];
    for (let i = 0; i < 2000; i++) q.push([range(-50, 500), range(-2, 30), range(-10, 40), range(0, 60)]);
    write({
      op: 'pure',
      fn: 'safety',
      args: q,
      out: q.map(([a, b, c, d]) => {
        const r = refugeCheck(a!, b!, c!, d!);
        return [toblerKmh(c!), walkingSpeedKmh(c!), walkingSpeedKmh(c!, false, false), r];
      }),
    });
  });
});

// What the runs above leave out (found with coverage.ts): fuel classes, fire records, every spread driver, the terrain
// lines, fronts the engine has to rebuild, a ridge wind nobody reports, an unknown time zone, a very large sweep.
const RARE = Number(process.env.FS_FUZZ_RARE ?? 60);

function fuels(w: TestWorld): void {
  const f = w.fuel as typeof w.fuel & { fuelClass?: Uint8Array; canopyHeightEff?: Float32Array; moistureOffset?: Float32Array };
  const N = w.N;
  const floats = (make: () => number): Float32Array => Float32Array.from({ length: N }, make);
  if (chance(0.8)) f.fuelClass = Uint8Array.from({ length: N }, () => (chance(0.3) ? 255 : int(0, 48)));
  if (chance(0.5)) f.canopyHeightEff = floats(() => (chance(0.3) ? NaN : range(0, 40)));
  if (chance(0.5)) f.moistureOffset = floats(() => (chance(0.5) ? 0 : range(-3, 3)));
  if (chance(0.3)) f.type.set(Uint8Array.from({ length: N }, () => int(0, 12)));
  f.timeSinceFire.set(floats(() => (chance(0.3) ? NaN : range(0, 30))));
  f.lastFireKind.set(Uint8Array.from({ length: N }, () => int(0, 3)));
  f.barkHazard.set(floats(() => (chance(0.3) ? 0 : range(0, 4.5))));
  f.surfaceLoad.set(floats(() => (chance(0.2) ? 0 : range(0, 25))));
  f.canopyCover.set(floats(() => range(0, 1)));
  f.elevatedHeight.set(floats(() => (chance(0.3) ? 0 : range(0, 4))));
}

const factors = () => ({
  base: range(0.001, 0.08),
  wind: chance(0.15) ? range(0.9, 1.5) : range(1, 60),
  moisture: range(0.2, 4),
  fuel: range(0.1, 3),
  slope: chance(0.1) ? range(16, 20) : range(0.2, 8),
  terrain: chance(0.5) ? range(1, 4) : range(0.05, 1),
  build: chance(0.3) ? undefined : range(0.3, 1.2),
  fireWindShare: range(0, 0.6),
  direction: chance(0.1) ? undefined : range(0.001, 1),
});

const parts = () => ({ anomaly: range(-4, 4), rainMemory: chance(0.5) ? 0 : range(0, 6), hoursSinceRainEff: range(0, 90), dew: chance(0.5) ? 0 : range(0, 4), offset: chance(0.6) ? 0 : range(-4, 4) });

/** Every per-cell state the texts branch on, on the whole grid. */
function states(w: TestWorld): void {
  const s = w.view;
  const a = s.aux;
  for (let k = 0; k < w.N; k++) {
    s.fire.driver[k] = int(0, 11);
    if (chance(0.05)) s.fire.spreadDir[k] = NaN;
    a.direction[k] = range(0, 1);
    a.attach[k] = chance(0.15) ? range(0, 1) : 0;
    a.vlsActive[k] = chance(0.15) ? 1 : 0;
    a.junction[k] = chance(0.2) ? range(1, 2) : 1;
    a.build[k] = range(0.2, 1.1);
    s.moistureAnomaly[k] = range(-4, 4);
    if (chance(0.3)) s.airRH[k] = range(85, 100);
    if (chance(0.3)) w.features.gullyAxis[k] = chance(0.3) ? NaN : range(0, 360);
    if (chance(0.1)) w.features.gullyBase[k] = chance(0.5) ? -1 : int(0, w.N - 1);
  }
  s.sunElevation = range(-30, 60);
}

/** A forecast that swings, rains and lacks upper air from hour to hour. */
function weather(w: TestWorld): void {
  let dir = range(0, 360);
  let speed = range(0, 15);
  for (const h of w.view.series.hours) {
    if (chance(0.15)) dir = wrapDeg(dir + range(-180, 180));
    if (chance(0.25)) speed = range(0, 22);
    h.windDir10 = dir;
    h.windSpeed10 = speed;
    h.temperature = range(2, 45);
    h.relativeHumidity = range(3, 100);
    h.precipitation = chance(0.05) ? range(0, 20) : chance(0.5) ? 0 : undefined;
    h.cloudCover = chance(0.2) ? undefined : range(0, 100);
    h.pressureLevels = chance(0.3)
      ? [850, 700, 500].filter(() => chance(0.85)).map((hPa) => ({ hPa, height: range(1000, 6000), temperature: range(-20, 30), relativeHumidity: range(3, 100), windSpeed: range(0, 35), windDir: range(230, 340) }))
      : undefined;
  }
  if (chance(0.1)) w.view.series.hours.length = int(0, 3);
}

/** Ties and gaps of the front and the head that a smooth world does not give. */
function gaps(w: TestWorld): void {
  const a = w.view.aux;
  if (chance(0.3)) a.frontDist = new Float32Array(0);
  if (chance(0.3)) a.direction.fill(0);
  a.headIndex = chance(0.5) ? -1 : int(0, w.N + 10);
  if (chance(0.3)) a.front = Int32Array.from([-1, w.N, ...a.front]);
  if (chance(0.2)) for (let k = 0; k < w.N; k++) w.view.windU[k] = chance(0.2) ? NaN : w.view.windU[k]!;
}

/** The front as a solver may hand it over: missing, without normals, or with one normal for each front cell. */
function front(w: TestWorld): void {
  const a = w.view.aux;
  const how = int(0, 3);
  if (how === 1) a.front = new Int32Array(0);
  if (how === 2) {
    a.frontNormalX = Float32Array.from(a.front, () => (chance(0.3) ? 0 : range(-1, 1)));
    a.frontNormalY = Float32Array.from(a.front, () => (chance(0.3) ? 0 : range(-1, 1)));
  }
  if (how === 3) {
    a.frontNormalX = new Float32Array(0);
    a.frontNormalY = new Float32Array(0);
  }
}

describe('fuzz: rare paths', () => {
  it('records the fuel line that is used when the fuel map gives none', () => {
    for (let n = 0; n < 4; n++) {
      const w = new TestWorld({ extentM: 1500 });
      fuels(w);
      const cells = Array.from({ length: 600 }, () => int(0, w.N - 1));
      write({ op: 'pure', fn: 'fuelLine', fuel: w.fuel, args: cells, out: cells.map((k) => localFuelSummary(w.fuel, k)) });
    }
  });

  it('runs the engine with what the other worlds leave out', () => {
    for (let n = 0; n < RARE; n++) {
      const w = world();
      fuels(w);
      if (chance(0.3)) w.view.series.timezone = pick(['Nowhere/City', '', 'Australia/Perth']);
      if (chance(0.4)) w.view.atmosDiag.uRidgeMedian = NaN;
      if (chance(0.2)) w.features.ridge.fill(0);
      if (chance(0.5)) weather(w);
      const eng = new InsightEngine(w.terrain, w.derived, w.fuel, w.features, {
        ...(chance(0.8) ? { startTime: w.startMs } : {}),
        ...(chance(0.5) ? { moistureBreakdown: () => (chance(0.8) ? parts() : null) } : {}),
      });
      const g = w.grid;
      const half = (g.nx * g.cellSize) / 2;
      let time = chance(0.7) ? 60 : range(0, 12) * 3600;
      // A clock in unix ms instead of seconds of the run.
      const absolute = chance(0.2);
      w.setTime(time);
      ignite(w);
      ignite(w);
      for (let c = 0; c < 3; c++) {
        w.setTime(time);
        evolve(w, time);
        states(w);
        if (chance(0.6)) front(w);
        gaps(w);
        if (absolute) w.view.time = w.startMs + time * 1000;
        eng.update(w.view);
        for (let q = 0; q < 20; q++) {
          w.factors = factors() as never;
          if (chance(0.08)) w.factors = { base: 0.01, wind: 1, moisture: 1, fuel: 1, slope: 1, terrain: 1, build: 1, fireWindShare: 0, direction: 1 };
          else if (chance(0.08)) w.factors = { ...w.factors, base: 0 };
          else if (chance(0.05)) w.factors = { ...w.factors, wind: NaN };
          w.evaluation = { intensity: range(0, 60000), flameHeight: range(0, 25), phase: int(0, 3), driver: int(0, 11), validated: chance(0.5), rH: range(0, 2), headDir: chance(0.1) ? NaN : range(0, 360) };
          const cells = w.view.aux.front;
          const k = cells.length && chance(0.7) ? pick(Array.from(cells)) : -1;
          eng.explainAt(k >= 0 ? w.x(k) : range(-half, half), k >= 0 ? w.y(k) : range(-half, half), w.view);
        }
        time += 60;
      }
      eng.forecastInsights(w.view.series, w.startMs, range(1, 30) * 3600, w.terrain.grid.origin.lon);
    }
  });

  it('sweeps a dead-man zone larger than its first queue', () => {
    for (const r of [2000, 3000]) {
      const w = new TestWorld({ extentM: 9030, temperature: 42, rh: 6, droughtFactor: 10, kbdi: 180, moisture: 4, windSpeed: 40 / 3.6, windDir: 315 });
      w.igniteDisc(0, 0, r);
      const time = w.startMs + 30 * 60e3;
      w.view.windOverrideFromMs = time;
      w.view.windUserChanges = [{ id: 'big', time, fromDir: 315, toDir: 225, preSpeed: 40 / 3.6, postSpeed: 90 / 3.6 }];
      const eng = new InsightEngine(w.terrain, w.derived, w.fuel, w.features, { startTime: w.startMs });
      for (let c = 0; c < 2; c++) {
        w.setTime(60 + 60 * c);
        eng.update(w.view);
      }
    }
  });
});
