// Makes the small committed goldens with the app's own codec (src/sim/remote/codec.ts). From the repository root, node_modules present:
//   node dotnet/Fs.Solver.Tests/Probes/make-frames.mjs dotnet/Fs.Solver.Tests/Probes/goldens
import { mkdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { gzipSync } from 'node:zlib';
import { createServer } from 'vite';

const out = resolve(process.argv[2]);
mkdirSync(out, { recursive: true });
const server = await createServer({ root: process.cwd(), configFile: false, logLevel: 'error', appType: 'custom', server: { middlewareMode: true, hmr: false } });
const load = (p) => server.ssrLoadModule(p);
const { encodeValue, encodeMessage } = await load('/src/sim/remote/codec.ts');
const { Simulation } = await load('/src/sim/simulation.ts');
const { syntheticScenario, pointIgnition } = await load('/src/sim/testing/scenarios.ts');
const { withoutContext } = await load('/src/sim/client.ts');
const save = (name, bytes) => writeFileSync(join(out, name), gzipSync(bytes, { level: 9 }));

// Every array kind, the numbers JSON cannot carry, strings and integer-like keys (as codec.test.ts).
const nan = new Float32Array(new Uint32Array([0x7fc00001, 0xffc12345, 0x7f800001]).buffer);
save('kinds.bin.gz', encodeValue({
  f32: new Float32Array([0, -0, 1.5, NaN, Infinity, -Infinity, 3.4028234663852886e38, 1e-45]),
  nan,
  f64: new Float64Array([Math.PI, -0, NaN, Number.MAX_VALUE, Number.MIN_VALUE]),
  i8: new Int8Array([-128, 0, 127]),
  u8: new Uint8Array([0, 1, 255]),
  u8c: new Uint8ClampedArray([0, 128, 255]),
  i16: new Int16Array([-32768, 0, 32767]),
  u16: new Uint16Array([0, 65535]),
  i32: new Int32Array([-2147483648, 2147483647]),
  u32: new Uint32Array([0, 4294967295]),
  i64: new BigInt64Array([-(2n ** 63n), 2n ** 63n - 1n]),
  u64: new BigUint64Array([0n, 2n ** 64n - 1n]),
  empty: new Float32Array(0),
  numbers: [NaN, Infinity, -Infinity, -0, 0, 2 ** 53, 5e-324, 1e21, 1e-7, 0.1 + 0.2, -123456.789],
  text: 'Katoomba é \u{1F525} "quoted" \\ \n \u0001 lone \ud800 surrogate \udc00 \u2028',
  keys: { 10: 'x', 2: 'y', b: 'z', a: 'w' },
  nested: [{ a: [true, false, null] }, []],
}));

// String(number) for random bit patterns, powers of ten and halves of them.
let seed = 12345;
const u32 = () => {
  seed = (seed + 0x6d2b79f5) >>> 0;
  let t = seed;
  t = Math.imul(t ^ (t >>> 15), t | 1);
  t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
  return (t ^ (t >>> 14)) >>> 0;
};
const view = new DataView(new ArrayBuffer(8));
const values = [];
for (let i = 0; i < 4000; i++) {
  view.setUint32(0, u32());
  view.setUint32(4, u32());
  values.push(view.getFloat64(0));
}
for (let e = -30; e <= 30; e++) values.push(10 ** e, -(10 ** e) / 3, 1.5 * 10 ** e, Math.fround(10 ** e));
for (let i = 0; i < 1000; i++) values.push(Math.fround(u32() / 65536), (u32() % 100000) / 100);
values.push(0, -0, NaN, Infinity, -Infinity, Number.MAX_VALUE, Number.MIN_VALUE, 2 ** 53, 1e21, 1e-6, 1e-7);
save('numbers.txt.gz', values.map((v) => {
  view.setFloat64(0, v);
  return `${view.getBigUint64(0).toString(16).padStart(16, '0')} ${String(v)}`;
}).join('\n') + '\n');

// Messages of a small real run (600 m, fast tier): init, ready, snapshot, explain, and the other message types.
const scenario = syntheticScenario({ extent: 600, duration: 900, ignitions: [pointIgnition('a', -100, 0, 0, 60)] });
save('init.bin.gz', encodeMessage({ type: 'init', scenario: withoutContext(scenario) }));
const sim = new Simulation(scenario, { tier: 'fast', skipSpinUp: true });
const ready = sim.forecastInsights;
sim.advance(120);
const snapshot = sim.snapshot();
save('snap.bin.gz', encodeMessage({ type: 'snapshot', snapshot }));
const messages = [
  { type: 'ready', forecastInsights: ready },
  { type: 'explain', reqId: 7, explanation: sim.explain(-100, 0) },
  { type: 'status', time: 12, running: true, speed: 900.5, until: 3600 },
  { type: 'status', time: 12, running: false, speed: 0 },
  { type: 'error', message: 'It broke.\n at x' },
  { type: 'rewound', time: 60 },
  { type: 'run', until: 3600 },
  { type: 'pause' },
  { type: 'ignite', ignition: pointIgnition('b', 10, -20, 0, 45) },
  { type: 'edit', edit: { kind: 'fuel', id: 'f1', shape: { kind: 'circle', x: 1, y: 2, radius: 30 }, surfaceHazardDelta: -1, setType: 3, moistureDelta: 2.5 }, time: 60 },
  { type: 'edit', edit: { kind: 'fuel', id: 'f2', shape: { kind: 'polygon', points: [[0, 0], [10, 0], [10, 10]] }, setTimeSinceFire: 0 }, time: 0 },
  { type: 'edit', edit: { kind: 'wind', id: 'w1', x: 0, y: 0, radius: 200, speed: 10, dir: 270, time: 0 }, time: 0 },
  { type: 'edit', edit: { kind: 'windDirection', id: 'd1', dir: 180, time: 600, madeAt: 60 }, time: 600 },
  { type: 'removeEdit', id: 'e1' },
  { type: 'removeIgnition', id: 'i1' },
  { type: 'explain', x: 1.5, y: -2, reqId: 7, time: 600 },
  { type: 'explain', x: 1.5, y: -2, reqId: 8 },
  { type: 'rewind', time: 120 },
  { type: 'setOption', key: 'maxStepS', value: 4 },
  { type: 'setOption', key: 'embers', value: false },
  { type: 'setQuality', tier: 'high' },
  { type: 'ping', t: 12.25 },
  { type: 'pong', t: 12.25 },
];
save('messages.txt.gz', messages.map((m) => Buffer.from(encodeMessage(m)).toString('base64')).join('\n') + '\n');
await server.close();
console.log('done', out);
