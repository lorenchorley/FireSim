// Goldens of lane P5 from the TypeScript: whole runs of the ember model on synthetic scenes, for the paths no recording
// reaches (sub-grid plume, full budget, budget change, domain exit, ambient profile, VLS crest, holdovers, checkpoint).
// EmberGoldenTests.cs builds the same scenes. Node 22, as the recordings (another V8 gives other last bits).
// From the repository root:
//   node dotnet/Fs.Solver.Tests/Embers/make-goldens.mjs dotnet/Fs.Solver.Tests/Embers/goldens
import { mkdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { gzipSync } from 'node:zlib';
import { createServer } from 'vite';

const out = resolve(process.argv[2]);
mkdirSync(out, { recursive: true });
const server = await createServer({ root: process.cwd(), configFile: false, logLevel: 'error', appType: 'custom', server: { middlewareMode: true, hmr: false } });
const load = (p) => server.ssrLoadModule(p);
const { EmberModel } = await load('/src/embers/EmberModel.ts');
const kit = await load('/src/embers/testing.ts');
const { Rng } = await load('/src/core/rng.ts');
const { encodeValue } = await load('/src/sim/remote/codec.ts');

const save = (name, value) => writeFileSync(join(out, name), gzipSync(encodeValue(value), { level: 9 }));

const PARTICLE = ['px', 'py', 'pz', 'up', 'vp', 'wp', 'age', 'vt0', 'tauB', 'flameEnd', 'W', 'zLaunch', 'maxH', 'sumU', 'sumV', 'cn', 'srcX', 'srcY', 'rx', 'ry', 'rz', 'riseT', 'fl13', 'tBirth', 'cls', 'state', 'srcClass', 'srcCell'];
const fnv = (h, bytes) => {
  for (let i = 0; i < bytes.length; i++) h = Math.imul(h ^ bytes[i], 16777619) >>> 0;
  return h;
};
const hashOf = (arrays) => arrays.reduce((h, a) => fnv(h, new Uint8Array(a.buffer, a.byteOffset, a.byteLength)), 0x811c9dc5) >>> 0;
const particleHash = (m) => hashOf(PARTICLE.map((k) => m[k].subarray(0, m.count)));
const draws = (seed, state) => {
  let inv = 1;
  for (let q = 0; q < 5; q++) inv = Math.imul(inv, 2 - Math.imul(0x6d2b79f5, inv)) >>> 0;
  return Math.imul((state - (seed >>> 0 || 0x9e3779b9)) >>> 0, inv) >>> 0;
};

const CLASSES = ['flake', 'ribbon', 'leaf', 'twig', 'heavy'];
const STATES = ['flaming', 'glowing', 'reflamed', 'holdover'];
const SOURCES = ['ridge', 'windward', 'leeward', 'valley'];
const OUTCOMES = ['discarded', 'shortRange', 'attempt'];
const eventRow = (e) => [e.x, e.y, e.cell, CLASSES.indexOf(e.emberClass), e.weight, e.p, e.pSpot, e.travel, e.flightTime, e.maxHeightAGL,
  STATES.indexOf(e.state), OUTCOMES.indexOf(e.outcome), +e.scheduled, +e.holdover, e.moisture, e.sourceCell, +e.leeEddy, e.ridgeDrop, SOURCES.indexOf(e.sourceClass)];
const spotRow = (s) => {
  const p = s.prov;
  return [s.x, s.y, s.t, s.travel, p.sourceCell, CLASSES.indexOf(p.emberClass), p.emitTime, p.maxHeightAGL, p.flightTime, p.distance,
    p.meanWindAloft[0], p.meanWindAloft[1], STATES.indexOf(p.landingState), p.landingMoisture, p.pIgnite, p.landingSlope, p.landingAspect,
    +p.leeEddy, p.ridgeDrop, p.convectiveNumber, SOURCES.indexOf(p.sourceClass)];
};
const rows = (list, row) => Float64Array.from(list.flatMap(row));

const statsOf = (m) => {
  const s = m.stats();
  return { ...s, classWeights: Float64Array.from(s.classWeights), classPopulation: Float64Array.from(s.classPopulation), emittedBrands: Float64Array.from(s.emittedBrands) };
};
const finalOf = (m, events, spots) => {
  const overlays = m.overlays();
  return {
    stats: statsOf(m),
    particles: m.particles().data,
    landing: overlays.landing.slice(),
    ignitions: overlays.ignitions.slice(),
    events: events.length,
    firstEvents: rows(events.slice(0, 20), eventRow),
    eventHash: hashOf([rows(events, eventRow)]),
    spots: rows(spots, spotRow),
    checkpoint: m.checkpoint(),
  };
};

const fill = (n, f) => Float32Array.from({ length: n }, (_, k) => f(k));

/** A planar front over a synthetic surface; see EmberGoldenTests.cs for the same scenes. */
function lineScene(name, s) {
  const g = kit.grid(s.extent, 30);
  const n = g.nx * g.ny;
  const xOf = (k) => g.x0 + (k % g.nx) * g.cellSize;
  const terrain = kit.terrainFrom(g, s.z);
  const fuel = kit.uniformFuel(g, s.fuel);
  const fire = kit.planarFire(g, s.front);
  const aux = kit.emptyAux(n);
  const lee = (k) => xOf(k) > 530 && xOf(k) < 900;
  if (s.vls) for (let k = 0; k < n; k++) aux.vlsActive[k] = lee(k) ? 1 : 0;
  aux.nc.fill(3);
  const env = { ...s.env };
  if (s.mountain) Object.assign(env, { sep: fill(n, (k) => (lee(k) ? 0.8 : 0)), uRidge: fill(n, () => 9), mountainPhenomena: true });
  const events = [];
  const spots = [];
  let m = new EmberModel(terrain, fuel, { maxEmbers: s.maxEmbers, tier: s.tier, ...(s.loft ? { loft: s.loft } : {}), onLanding: (e) => events.push(e) }, new Rng(s.seed));
  m.setEnvironment(env);
  let now = 0;
  const base = kit.planarLanding(g, fire, s.front, () => now, { moisture: 4, fuelTempC: 35 });
  const families = ['vesta2', 'pine', 'heath', 'grass', 'none'];
  const landing = (x, y) => {
    const info = base(x, y);
    info.moisture = x > 0 ? 9 : 4;
    info.surfaceHazard = Math.abs(y) < 300 ? 3.6 : 1.4;
    info.family = families[Math.floor(Math.abs(y) / 100) % 5];
    info.curing = 60;
    return info;
  };
  const west = kit.powerLawWind(s.u10, s.windFrom);
  const wind = (x, y, z, o) => {
    west(x, y, z, o);
    if (x < 0) o[2] = 0.2;
  };
  const turb = (x, y, _z, o) => {
    o[0] = 1200 + 0.2 * x;
    o[1] = x < -800 ? 0 : 2 + 0.0002 * y;
    o[2] = 0.7;
  };
  const steps = [];
  let mid = null;
  for (let t = 0; t < s.seconds; t += 10) {
    if (t === s.envAt) m.setEnvironment(s.laterEnv);
    if (t === s.shrinkAt) m.setMaxEmbers(s.shrinkTo);
    if (t === s.checkpointAt) mid = structuredClone(m.checkpoint());
    now = t;
    m.emit(fire, fuel, kit.burningAt(fire, t, 10, 200), 10, t, aux);
    now = t + 10;
    m.step(10, wind, turb, landing, (x, y, travel, prov) => spots.push({ x, y, t: now, travel, prov }));
    steps.push(m.count, m.nAct, draws(s.seed, m.rng.state), particleHash(m), spots.length, events.length);
  }
  save(`${name}.bin.gz`, { steps: Float64Array.from(steps), mid, ...finalOf(m, events, spots) });
  console.log(name, 'particles', m.count, 'events', events.length, 'spots', spots.length, 'dropped', m.dropped, 'left', m.leftDomain);
}

const later = {
  weather: {
    time: 0, temperature: 28, relativeHumidity: 20, windSpeed10: 12, windDir10: 265,
    windProfile: [{ heightAGL: 5, speed: 6, dir: 250 }, { heightAGL: 80, speed: 15, dir: 262 }, { heightAGL: 80.5, speed: 16, dir: 262 }],
    pressureLevels: [{ hPa: 850, height: 1500, temperature: 15, relativeHumidity: 30, windSpeed: 20, windDir: 270 },
      { hPa: 925, height: 520, temperature: 22, relativeHumidity: 25, windSpeed: 14, windDir: 268 }],
  },
  modelTopAGL: 400,
};
const ridge = (x, y) => 500 + Math.max(0, 200 - Math.abs(x - 500) * 0.25) + 0.01 * y;

lineScene('plume', {
  extent: 6000, z: ridge, fuel: { flags: 12, barkHazard: 3.5, canopyHeight: 12 },
  front: { x0: -1500, y0: 0, dirDeg: 80, ros: 0.5, intensity: 14000, flameHeight: 18, halfLength: 600 },
  tier: 'standard', maxEmbers: 120, seed: 5, u10: 14, windFrom: 260, seconds: 900, vls: true, mountain: true,
  env: { temperatureC: 32, nSquared: 1e-4 }, envAt: 300, laterEnv: later, shrinkAt: 600, shrinkTo: 60, checkpointAt: 450,
});
lineScene('exits', {
  extent: 3000, z: () => 500, fuel: {},
  front: { x0: -500, y0: 0, dirDeg: 90, ros: 0.6, intensity: 20000, flameHeight: 25, halfLength: 400 },
  tier: 'fast', maxEmbers: 100, seed: 9, u10: 25, windFrom: 270, seconds: 400, vls: false, mountain: false,
  env: { temperatureC: 35 }, envAt: 200, laterEnv: { plumeTopAGL: 2500, ambientMoisture: 7, ambientFuelTempC: 33 }, checkpointAt: 100,
});
lineScene('crest', {
  extent: 4000, z: ridge, fuel: { barkHazard: 3 },
  front: { x0: 560, y0: 0, dirDeg: 90, ros: 0.5, intensity: 8000, flameHeight: 12, halfLength: 800 },
  tier: 'fast', loft: 'none', maxEmbers: 3000, seed: 11, u10: 9, windFrom: 270, seconds: 600, vls: true, mountain: true,
  env: { airDensity: 1.1 }, checkpointAt: 300, shrinkAt: 400, shrinkTo: 200,
});

// A full store: the oldest glowing leaf or twig is dropped for a newborn, and a newborn is refused when none is left.
{
  const g = kit.grid(6000, 60);
  const m = new EmberModel(kit.flatTerrain(g, 300), kit.uniformFuel(g), { maxEmbers: 40, tier: 'fast' }, new Rng(4));
  m.setEnvironment({ airDensity: 1.1 });
  const accepted = [];
  const inject = (count) => {
    for (let q = 0; q < count; q++) {
      accepted.push(+m.injectParticle({ x: -500 + 20 * q, y: 0, z: 2300 + q, emberClass: CLASSES[q % 5], vt0: 3 + (q % 4), tauB: 600, tauF: 0.5 + (q % 3) }));
    }
  };
  const open = { moisture: 30, fuelType: 4, burnable: false, burnt: false, fuelTempC: 20, surfaceHazard: 0, nearSurfaceHazard: 0, family: 'vesta2',
    curing: 0, bedWindMs: 0, distToFront: 1e9, frontDirX: 0, frontDirY: 0, rosLocal: 0 };
  const steps = [];
  const run = (count) => {
    for (let q = 0; q < count; q++) {
      m.step(1, kit.uniformWind(2, 0), kit.constTurb(1500, 2, 0.8), () => open, () => {});
      steps.push(m.count, m.dropped, draws(4, m.rng.state), particleHash(m));
    }
  };
  inject(30);
  run(3);
  inject(20);
  run(3);
  inject(30);
  run(3);
  save('full.bin.gz', { accepted: Uint8Array.from(accepted), steps: Float64Array.from(steps), mid: null, ...finalOf(m, [], []) });
  console.log('full dropped', m.dropped, 'refused', accepted.filter((a) => !a).length);
}

// Injected brands: delays, cancelled ignitions, holdovers (with a small cap) and their conversion.
{
  const g = kit.grid(3000, 30);
  const terrain = kit.flatTerrain(g, 500);
  const fuel = kit.uniformFuel(g);
  const events = [];
  const spots = [];
  const m = new EmberModel(terrain, fuel, { maxEmbers: 150, tier: 'fast', params: { ignition: { maxHoldovers: 20 } }, onLanding: (e) => events.push(e) }, new Rng(21));
  m.setEnvironment({ airDensity: 1.1 });
  const accepted = [];
  for (let q = 0; q < 200; q++) {
    accepted.push(+m.injectParticle({ x: -1000 + 10 * q, y: (q % 10) * 30, z: 501 + (q % 7) * 40, emberClass: CLASSES[q % 5], vt0: 3 + (q % 8), tauB: 600,
      tauF: q % 3 === 0 ? 100 : 0.01, weight: 1 + q * 3 }));
  }
  let moisture = 5;
  let burnt = false;
  const landing = (x, y) => ({
    moisture, fuelType: 4, burnable: x < 700, burnt: burnt && y > 150, fuelTempC: 30, surfaceHazard: x < 0 ? 3.5 : 2, nearSurfaceHazard: 2.9,
    family: 'vesta2', curing: 100, bedWindMs: 1, distToFront: 5000, frontDirX: 1, frontDirY: 0, rosLocal: 0.2,
  });
  const steps = [];
  let t = 0;
  const run = (count, dt) => {
    for (let q = 0; q < count; q++, t += dt) {
      m.step(dt, kit.uniformWind(0.5, 0.2), kit.noTurb, landing, (x, y, travel, prov) => spots.push({ x, y, t: t + dt, travel, prov }));
      const st = m.stats();
      steps.push(m.count, st.holdovers, st.pendingIgnitions, draws(21, m.rng.state), particleHash(m), spots.length);
    }
  };
  run(5, 1);
  run(20, 10);
  moisture = 40;
  run(40, 5);
  moisture = 12;
  burnt = true;
  run(60, 60);
  moisture = 4;
  burnt = false;
  run(240, 60);
  save('holdovers.bin.gz', { accepted: Uint8Array.from(accepted), steps: Float64Array.from(steps), mid: null, ...finalOf(m, events, spots) });
  console.log('holdovers events', events.length, 'spots', spots.length);
}

await server.close();
