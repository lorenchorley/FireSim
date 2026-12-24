/**
 * Records every call of the fire model (FireSpreadModel) with its inputs, and the digests of its whole state after each call.
 * FireSpreadReplayTests.cs replays the calls on the C# model and compares. It reads src/ and never edits it.
 *
 *   node dotnet/Fs.Solver.Tests/FireSpread/record/run.mjs OUT_DIR NAME...
 *
 * NAME: a fixture folder under $FIX (its init.bin is run by the app's own Simulation), or `synthetic:<case>`.
 * Output: OUT_DIR/<name>/log.jsonl (one JSON object per line), blobs.bin, meta.json. FS_DUMP=a,b writes the full state
 * arrays of those call numbers too (to find a difference).
 */
import { createHash } from 'node:crypto';
import { closeSync, mkdirSync, openSync, readFileSync, writeFileSync, writeSync } from 'node:fs';
import { join } from 'node:path';
import { FireSpreadModel } from '../../../../src/fire/spread/FireSpreadModel';
import { terrainDerived } from '../../../../src/terrain';
import { decodeMessage } from '../../../../src/sim/remote/codec';
import { Simulation } from '../../../../src/sim/simulation';
import { SYNTHETIC } from './synthetic';

/* eslint-disable @typescript-eslint/no-explicit-any */
type Any = any;

const OUT = process.argv[2]!;
const NAMES = process.argv.slice(3);
const DUMP = new Set((process.env.FS_DUMP ?? '').split(',').filter(Boolean).map(Number));
const PROBE_EVERY = Number(process.env.FS_PROBE_EVERY ?? 50);

/** Numbers JSON cannot carry are strings. */
const num = (v: number): number | string => (Object.is(v, -0) ? '-0' : Number.isFinite(v) ? v : String(v));
const plain = (v: Any): Any => {
  if (typeof v === 'number') return num(v);
  if (Array.isArray(v)) return v.map(plain);
  if (v && typeof v === 'object') return Object.fromEntries(Object.entries(v).map(([k, x]) => [k, plain(x)]));
  return v;
};

/** SHA-1 of the bytes, every NaN written as the same NaN (.NET and V8 have different default NaN bits). */
function digest(a: ArrayBufferView): string {
  let view: ArrayBufferView = a;
  if (a instanceof Float32Array || a instanceof Float64Array) {
    let copy: Float32Array | Float64Array | null = null;
    for (let i = 0; i < a.length; i++) {
      if (a[i] !== a[i]) {
        copy ??= a.slice();
        copy[i] = NaN;
      }
    }
    if (copy) view = copy;
  }
  return createHash('sha1').update(new Uint8Array(view.buffer, view.byteOffset, view.byteLength)).digest('hex').slice(0, 16);
}

const KIND = new Map<Any, string>([[Float32Array, 'f32'], [Float64Array, 'f64'], [Uint8Array, 'u8'], [Int32Array, 'i32'], [Uint16Array, 'u16'], [Uint32Array, 'u32'], [Int8Array, 'i8'], [Int16Array, 'i16']]);

class Recording {
  private readonly log: number;
  private readonly blobs: number;
  private pos = 0;
  private readonly seen = new Map<string, Any>();
  calls = 0;
  steps = 0;
  readonly reached: Record<string, number> = {};

  constructor(readonly dir: string) {
    mkdirSync(dir, { recursive: true });
    this.log = openSync(join(dir, 'log.jsonl'), 'w');
    this.blobs = openSync(join(dir, 'blobs.bin'), 'w');
  }

  write(entry: Any): void {
    writeSync(this.log, JSON.stringify(entry) + '\n');
  }

  blob(a: Any): Any {
    const kind = KIND.get(a.constructor)!;
    const key = `${kind}:${a.length}:${digest(a)}`;
    let ref = this.seen.get(key);
    if (!ref) {
      ref = { $b: this.pos, k: kind, n: a.length };
      const bytes = new Uint8Array(a.buffer, a.byteOffset, a.byteLength);
      writeSync(this.blobs, bytes);
      this.pos += bytes.byteLength;
      this.seen.set(key, ref);
    }
    return ref;
  }

  /** An object with typed arrays as blob references; functions and nested classes are left out. */
  object(o: Any, keys?: string[]): Any {
    const out: Record<string, Any> = {};
    for (const k of keys ?? Object.keys(o)) {
      const v = o[k];
      if (v === undefined || typeof v === 'function') continue;
      if (ArrayBuffer.isView(v)) out[k] = this.blob(v);
      else if (typeof v === 'number') out[k] = num(v);
      else if (typeof v === 'string' || typeof v === 'boolean' || v === null) out[k] = v;
      else if (k === 'grid' || k === 'thresholds') out[k] = plain(v);
    }
    return out;
  }

  count(what: string, n = 1): void {
    this.reached[what] = (this.reached[what] ?? 0) + n;
  }

  close(extra: Any): void {
    closeSync(this.log);
    closeSync(this.blobs);
    writeFileSync(join(this.dir, 'meta.json'), JSON.stringify({ calls: this.calls, steps: this.steps, blobBytes: this.pos, reached: this.reached, ...extra }, null, 2));
  }
}

const ENV_ARRAYS = ['windU', 'windV', 'windBgU', 'windBgV', 'fireIndU', 'fireIndV', 'uRidge', 'moisture', 'availability', 'fuelTempC', 'airT', 'airRho'];

function envOf(rec: Recording, env: Any): Any {
  const out: Record<string, Any> = {
    droughtFactor: num(env.droughtFactor), kbdi: num(env.kbdi), time: num(env.time), mountainPhenomena: env.mountainPhenomena,
    pyrogenicOn: env.pyrogenicOn, coupling: num(env.coupling),
    weather: plain({ windDir10: env.weather.windDir10, windSpeed10: env.weather.windSpeed10, temperature: env.weather.temperature, relativeHumidity: env.weather.relativeHumidity, time: env.weather.time }),
  };
  for (const k of ENV_ARRAYS) out[k] = rec.blob(env[k]);
  return out;
}

/** Every array and scalar of the fire: the field, the aux arrays and the checkpoint. */
function stateOf(model: Any): Map<string, Any> {
  const out = new Map<string, Any>();
  const f = model.field;
  for (const k of ['arrivalTime', 'burnState', 'ros', 'intensity', 'flameHeight', 'spreadDir', 'driver', 'phase']) out.set(`field.${k}`, f[k]);
  const a = model.aux();
  for (const k of ['vls', 'vlsActive', 'sep', 'attach', 'junction', 'build', 'heatFlux', 'frontDist', 'nc', 'cfb', 'direction', 'front', 'frontNormalX', 'frontNormalY']) out.set(`aux.${k}`, a[k]);
  out.set('heatRelease', model.heatRelease());
  out.set('crownShare', model.crownShare());
  out.set('frontCells', model.frontCells());
  const cp = model.checkpoint();
  out.set('cp.band', cp.band);
  out.set('cp.touched', cp.cells.touched);
  for (const [k, v] of Object.entries(cp.cells.arrays)) out.set(`cp.${k}`, v);
  for (const k of ['active', 'burnFront', 'junList', 'pendingIgn', 'pendingDrv']) out.set(`cp.${k}`, cp[k]);
  out.set('cp.zones.active', cp.zones.active);
  out.set('cp.zones.tAct', cp.zones.tAct);
  out.set('cp.zones.tp', cp.zones.tp);
  out.set('cp.zones.last', cp.zones.last);
  out.set('scalars', {
    t: cp.t, stamp: cp.stamp, subCount: cp.subCount, rng: cp.rng, zoneCount: cp.zones.count, ...cp.scalars, headIndex: a.headIndex, leftDomain: a.leftDomain,
    firePowerW: model.firePowerW(), maxStableDt: model.maxStableDt(),
  });
  out.set('pendingDebris', cp.pendingDebris);
  out.set('debris', cp.debris.map((d: Any) => ({ t: d.t, path: digest(d.path) })));
  out.set('overCap', cp.overCap);
  // The whole level set, the speed coefficients of the model's hook among it: the checkpoint keeps only the touched cells.
  for (const k of ['phi', 'sA2', 'sB2', 'sC', 'sEx', 'sEy', 'sVls', 'sJun', 'sBurnt', 'sTx', 'sTy', 'prepStamp', 'inBand']) out.set(`ls.${k}`, model.ls[k]);
  return out;
}

function stateDigests(rec: Recording, model: Any): Any {
  const dump = DUMP.has(rec.calls);
  const h: Record<string, Any> = {};
  for (const [k, v] of stateOf(model)) {
    if (ArrayBuffer.isView(v)) h[k] = dump ? { h: digest(v), a: rec.blob(v) } : digest(v);
    else h[k] = plain(v);
  }
  return h;
}

/** The values the explanations read, at a fixed set of cells. It changes no state of the fire. */
function probe(rec: Recording, model: Any): void {
  const env = model.env;
  if (!env) return;
  const n: number = model.n;
  const cells = new Set<number>();
  for (let i = 0; i < 60; i++) cells.add((i * 7919 + 101) % n);
  const front = model.aux().front as Int32Array;
  for (let i = 0; i < front.length; i += Math.max(1, Math.floor(front.length / 20))) {
    const k = front[i]!;
    cells.add(k);
    if (k + 1 < n) cells.add(k + 1);
    if (k + model.nx < n) cells.add(k + model.nx);
    if (k >= model.nx) cells.add(k - model.nx);
  }
  const list = [...cells];
  const out = list.map((k) => {
    const ev = model.evaluateCell(k, env);
    const fx = model.factorsAt(k);
    return plain({ k, ev, fx, age: model.ageAt(k), consumed: model.fuelConsumed(k), validated: model.validatedAt(k) });
  });
  const shown = model.shown();
  rec.write({
    op: 'probe', env: envOf(rec, env), cells: out,
    shown: { ros: digest(shown.field.ros), intensity: digest(shown.field.intensity), flameHeight: digest(shown.field.flameHeight), nc: digest(shown.aux.nc) },
  });
}

let current: Recording | null = null;
let depth = 0;
const known = new WeakSet<object>();

function ctorOf(rec: Recording, model: Any): void {
  if (known.has(model)) return;
  known.add(model);
  const terrain = model.terrain;
  rec.write({
    op: 'ctor',
    terrain: rec.object(terrain),
    derived: rec.object(terrainDerived(terrain)),
    features: rec.object(model.features.data()),
    fuel: { ...rec.object(model.fuel), sources: model.fuel.sources },
    mountainPhenomena: model.opts.mountainPhenomena,
    rng: model.rng.state,
    params: model.P,
  });
}

/** Wraps a method of the model. Only the calls from outside the model are recorded. */
function wrap(name: string, entry: (rec: Recording, model: Any, args: Any[]) => Any, after?: (rec: Recording, model: Any, ret: Any, e: Any) => void, state = true): void {
  const proto = FireSpreadModel.prototype as Any;
  const original = proto[name] as (...a: Any[]) => Any;
  proto[name] = function (this: Any, ...args: Any[]): Any {
    const rec = current;
    if (!rec || depth > 0) return original.apply(this, args);
    depth++;
    try {
      ctorOf(rec, this);
      const e = { op: name, ...entry(rec, this, args) };
      const ret = original.apply(this, args);
      rec.calls++;
      after?.(rec, this, ret, e);
      if (state) e.state = stateDigests(rec, this);
      rec.write(e);
      if (name === 'step') {
        rec.steps++;
        reach(rec, this);
        if (rec.steps % PROBE_EVERY === 0) probe(rec, this);
      }
      return ret;
    } finally {
      depth--;
    }
  };
}

/** Which of the model's mechanisms this recording goes through. */
function reach(rec: Recording, m: Any): void {
  for (let z = 1; z <= m.zoneCount; z++) if (m.zActive[z] === 1) rec.count('stepsWithActiveVlsZone');
  if (m.junCount > 0) rec.count('stepsWithJunctions');
  if (m.debrisList.length > 0) rec.count('stepsWithDebris');
  if (m.pendingDebris.length > 0) rec.count('stepsWithPendingDebris');
  if (m.overCap.size > 0) rec.count('stepsWithOverCap');
}

const envCall = (rec: Recording, _m: Any, a: Any[]): Any => ({ env: envOf(rec, a[0]) });

wrap('setTime', (_r, _m, a) => ({ t: num(a[0]) }));
// An ignition updates the front with the environment of the last step, which the app has changed in place since.
const lastEnv = (rec: Recording, m: Any): Any => (m.env ? envOf(rec, m.env) : null);
wrap('ignite', (rec, m, a) => ({ ign: plain(a[0]), env: lastEnv(rec, m) }));
wrap('igniteAt', (rec, m, a) => ({ x: num(a[0]), y: num(a[1]), time: num(a[2]), driver: a[3] ?? null, env: lastEnv(rec, m) }), (rec, _m, ret, e) => {
  e.ret = ret;
  rec.count(ret ? 'spotIgnitions' : 'spotRefused');
});
wrap('refreshMoistureCache', envCall);
wrap('refreshMasks', envCall);
wrap('prepare', envCall);
wrap('step', (rec, _m, a) => ({ dt: num(a[0]), env: envOf(rec, a[1]) }));
wrap('stepFixed', (rec, _m, a) => ({ dt: num(a[0]), env: envOf(rec, a[1]) }));
wrap('minuteTasks', envCall);
wrap('refreshFuel', (rec, m, a) => ({ cells: a[0] ? Array.from(a[0]) : null, fuel: rec.object(m.fuel) }));
wrap('headCells', (_r, _m, a) => ({ min: a[3] === undefined ? null : num(a[3]) }), (rec, _m, ret, e) => {
  e.ret = ret;
  rec.count('headCellsCalls');
}, false);
{
  // headCells writes into the caller's buffers: record them after the call.
  const proto = FireSpreadModel.prototype as Any;
  const wrapped = proto.headCells as (...a: Any[]) => Any;
  proto.headCells = function (this: Any, ...args: Any[]): Any {
    const rec = current;
    const outer = depth === 0;
    const ret = wrapped.apply(this, args);
    if (rec && outer) {
      const [mask, dirX, dirY] = args as [Uint8Array, Float32Array, Float32Array];
      const x = new Float32Array(dirX.length);
      const y = new Float32Array(dirY.length);
      for (let k = 0; k < mask.length; k++) {
        if (mask[k]) {
          x[k] = dirX[k]!;
          y[k] = dirY[k]!;
        }
      }
      rec.write({ op: 'headCellsOut', mask: digest(mask), dirX: digest(x), dirY: digest(y) });
    }
    return ret;
  };
}
wrap('takeDebrisIgnitions', () => ({}), (rec, _m, ret, e) => {
  e.ret = plain(ret);
  rec.count('debrisIgnitions', ret.length);
}, false);
wrap('takeBreachEvents', () => ({}), (rec, _m, ret, e) => {
  e.ret = plain(ret);
  rec.count('breachDraws', ret.length);
}, false);

function runFixture(name: string, rec: Recording): Any {
  const fix = process.env.FIX ?? '/work/fixtures';
  const msg = decodeMessage(readFileSync(join(fix, name, 'init.bin'))) as Any;
  const meta = JSON.parse(readFileSync(join(fix, name, 'meta.json'), 'utf8'));
  const to = process.env.FS_TO ? Number(process.env.FS_TO) : meta.runToS;
  const sim = new Simulation(msg.scenario, { minSnapshotWallMs: 0 });
  sim.spinUp();
  sim.advance(to);
  const f = (sim as Any).fire.field;
  probe(rec, (sim as Any).fire);
  let burnt = 0;
  for (const t of f.arrivalTime as Float32Array) if (t < Infinity) burnt++;
  // The fixture's own run: the recording is of the same fire when the arrival times agree.
  let sameAsFixture: boolean | null = null;
  if (to === meta.runToS) {
    const want = readFileSync(join(fix, name, 'arrival.f32'));
    const have = Float32Array.from(f.arrivalTime as Float32Array, (t) => (Number.isFinite(t) ? t : -1));
    sameAsFixture = Buffer.compare(want, Buffer.from(have.buffer)) === 0;
  }
  return { runToS: to, burntCells: burnt, sameAsFixture };
}

for (const name of NAMES) {
  const t0 = performance.now();
  const rec = new Recording(join(OUT, name.replace(':', '-')));
  current = rec;
  let extra: Any;
  if (name.startsWith('synthetic:')) {
    const model = SYNTHETIC[name.slice('synthetic:'.length)]!() as Any;
    probe(rec, model);
    let burnt = 0;
    for (const t of model.field.arrivalTime as Float32Array) if (t < Infinity) burnt++;
    extra = { burntCells: burnt };
  } else extra = runFixture(name, rec);
  current = null;
  rec.close({ name, ...extra, wallS: Math.round((performance.now() - t0) / 100) / 10 });
  console.log(name, JSON.stringify({ calls: rec.calls, steps: rec.steps, ...extra, reached: rec.reached }));
}
