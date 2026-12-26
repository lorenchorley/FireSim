// The slow-link measurement of desktop/linkMeasure.ts, with the same client in front of either host: a real run streams its
// pictures through a simulated link. It shows what the flow control does to the host's memory and to what the page waits for.
// One machine, no loss, no jitter, no Wi-Fi, and a client that is not a phone. Linux only (/proc).
//
//   $NODE22 conformance/link.mjs cs|node katoomba30|synthetic10 loopback|MBIT:RTT_MS HIGH:LOW|off RUN_S
//
// HIGH:LOW in MiB (8:4 is the host's own pair), off: a pair so high that it never acts. Prints one line of JSON.
// Build conformance/Launcher in Release first.
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { build, OUT, ROOT } from './build.mjs';

const MIB = 1024 * 1024;
const [which, name, linkArg, holdArg, runArg] = process.argv.slice(2);
const runTo = Number(runArg);
const link = /^(\d+(?:\.\d+)?):(\d+(?:\.\d+)?)$/.exec(linkArg ?? '');
const hold = /^(\d+):(\d+)$/.exec(holdArg ?? '');
if (!['cs', 'node'].includes(which) || !['katoomba30', 'synthetic10'].includes(name) || (linkArg !== 'loopback' && !link) || (holdArg !== 'off' && !hold) || !(runTo > 0)) {
  console.error('usage: node conformance/link.mjs cs|node katoomba30|synthetic10 loopback|MBIT:RTT_MS HIGH:LOW|off RUN_S');
  process.exit(2);
}
await build();
const load = (file) => import(pathToFileURL(join(OUT, `${file}.mjs`)).href);
const { setNodePublicDir } = await load('assets');
setNodePublicDir(join(ROOT, 'public'));
const { demoScenario, pointIgnition, syntheticScenario, withIgnitions } = await load('scenarios');
const { throttledLink } = await load('throttle');
const { codec, session, sleep, start } = await import('./support.mjs');

const percentile = (xs, p) => (xs.length ? [...xs].sort((a, b) => a - b)[Math.min(xs.length - 1, Math.floor((p / 100) * xs.length))] : null);
const round = (x, d = 1) => (x === null ? null : Math.round(x * 10 ** d) / 10 ** d);
const max = (xs) => (xs.length ? Math.max(...xs) : null);
/** The resident size of a process now and at its peak (MiB). */
function memoryOf(pid) {
  const text = readFileSync(`/proc/${pid}/status`, 'utf8');
  const mib = (key) => Number(new RegExp(`^${key}:\\s+(\\d+) kB`, 'm').exec(text)?.[1] ?? 0) / 1024;
  return { rss: mib('VmRSS'), peak: mib('VmHWM') };
}

const { context: _context, ...scenario } =
  name === 'synthetic10'
    ? syntheticScenario({ extent: 6000, cellSize: 10, duration: 3600, ignitions: [pointIgnition('a', -1000, 0, 0, 60)], options: { snapshotInterval: 60, tier: 'fast', maxEmbers: 2000, seed: 11 } })
    : withIgnitions(await demoScenario({ startCivil: [2025, 12, 20, 14], extent: 6000, tier: 'fast', duration: 3600 }), [pointIgnition('escarpment', -2170, 900, 0, 60)], { snapshotInterval: 60, tier: 'fast', seed: 11 });
const init = codec.encodeMessage({ type: 'init', scenario });

const after = [];
const h = await start(
  { after: (f) => after.push(f) },
  { engine: 'worker', minSnapshotWallMs: 0, maxSessions: 1, threads: 1, highWaterBytes: (hold ? Number(hold[1]) : 4096) * MIB, lowWaterBytes: (hold ? Number(hold[2]) : 2048) * MIB },
  which,
);
const throttle = link ? await throttledLink({ host: '127.0.0.1', port: h.port }, { bitsPerSecond: Number(link[1]) * 1e6, oneWayDelayMs: Number(link[2]) / 2 }) : null;
if (throttle) h.port = throttle.port; // the page speaks to the link
await sleep(700);
const idle = memoryOf(h.child.pid);

const p = await session(h);
const seen = { ready: null, first: null, end: null, bytes: 0, frames: 0, snapshots: 0, last: -1, pausedAt: null, pauseMs: null, error: null, closed: null };
const decodeMs = [];
const pongMs = [];
const ahead = [];
const pings = new Map();
const explainMs = [];
const explains = new Map();
const rss = [];
p.closed.then((c) => (seen.closed ??= c.code));
const t0 = performance.now();
void (async () => {
  for (;;) {
    const { data } = await p.next(3_600_000);
    const now = performance.now();
    seen.frames++;
    seen.bytes += data.length;
    const m = codec.decodeMessage(new Uint8Array(data));
    decodeMs.push(performance.now() - now);
    if (m.type === 'ready') seen.ready ??= now;
    else if (m.type === 'error') seen.error = m.message;
    else if (m.type === 'snapshot') {
      seen.first ??= now;
      seen.snapshots++;
      seen.last = m.snapshot.time;
    } else if (m.type === 'status') {
      if (seen.pausedAt !== null && seen.pauseMs === null && !m.running) {
        seen.pauseMs = now - seen.pausedAt;
        p.command({ type: 'run', until: runTo });
      }
      if (!m.running && m.time >= runTo - 1e-6 && seen.last >= runTo - 1e-6) seen.end ??= now;
    } else if (m.type === 'pong') {
      pongMs.push(now - m.t);
      ahead.push((seen.bytes - (pings.get(m.t) ?? seen.bytes)) / MIB);
      pings.delete(m.t);
    } else if (m.type === 'explain' && explains.has(m.reqId)) {
      explainMs.push(now - explains.get(m.reqId));
      explains.delete(m.reqId);
    }
  }
})().catch(() => undefined);

const over = () => seen.closed !== null || seen.error !== null;
const timers = [setInterval(() => rss.push(memoryOf(h.child.pid).rss), 250)];
p.send(init);
for (let i = 0; i < 12_000 && seen.first === null && !over(); i++) await sleep(25);
const t1 = performance.now();
p.command({ type: 'run', until: runTo });
let request = 0;
timers.push(
  setInterval(() => {
    const t = performance.now();
    pings.set(t, seen.bytes);
    p.command({ type: 'ping', t });
  }, 250),
  setInterval(() => {
    explains.set(++request, performance.now());
    p.command({ type: 'explain', x: 0, y: 0, reqId: request });
  }, 2000),
  setInterval(() => {
    if (seen.pausedAt !== null || seen.end !== null || seen.snapshots < 5) return;
    seen.pausedAt = performance.now();
    p.command({ type: 'pause' });
  }, 50),
);
for (let i = 0; i < 12_000 && seen.end === null && !over(); i++) await sleep(50);
const t2 = seen.end ?? performance.now();
for (const t of timers) clearInterval(t);
await sleep(300);
const end = memoryOf(h.child.pid);
p.destroy();
await sleep(2000);
const left = memoryOf(h.child.pid);
if (throttle) await throttle.close();
for (const f of after) await f();

console.log(
  JSON.stringify({
    host: which, scenario: name, ground: scenario.terrain.source, link: linkArg, hold: holdArg, runToS: runTo,
    ok: seen.end !== null, closeCode: seen.closed, error: seen.error,
    scenarioMiB: round(init.byteLength / MIB), firstPictureMs: seen.first && round(seen.first - t0, 0), readyMs: seen.ready && round(seen.ready - t0, 0),
    runMs: round(t2 - t1, 0), snapshots: seen.snapshots, frames: seen.frames, receivedMiB: round(seen.bytes / MIB), throughputMiBps: round(seen.bytes / MIB / ((t2 - t1) / 1000)),
    decodeMs: { p50: round(percentile(decodeMs, 50), 2), max: round(max(decodeMs)) },
    pong: { n: pongMs.length, p50: round(percentile(pongMs, 50)), p95: round(percentile(pongMs, 95)), max: round(max(pongMs)), aheadMiBMax: round(max(ahead)) },
    explain: { n: explainMs.length, p50: round(percentile(explainMs, 50)), max: round(max(explainMs)) },
    pauseToStatusMs: round(seen.pauseMs, 0),
    hostRssMiB: { idle: Math.round(idle.rss), peak: Math.round(end.peak), end: Math.round(end.rss), sampledMax: Math.round(max(rss) ?? 0), left: Math.round(left.rss) },
    slowLinkSaid: h.logs.some((l) => l.includes('slow link')), closedForSlowness: h.logs.some((l) => l.includes('waited to be sent for over')),
  }),
);
process.exit(seen.end === null ? 1 : 0);
