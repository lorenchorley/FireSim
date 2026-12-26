// The same session on the TypeScript host and on Fs.Host, with the real simulation behind both: build, light a fire, run,
// go back, change the wind, run again, ask for an explanation. Every message is decoded by the TypeScript codec and
// compared value by value. Left out: status messages, and what a clock measured (snapshot.engine, stats.msPerSimMinute).
//
//   $NODE22 conformance/real-session.mjs [fast|standard|high] [EXTENT_M] [RUN_S] [THREADS]      (build conformance/Launcher in Release first)
//
// Node 22 only: it is the reference of the port (docs/plans/dotnet/CONTRACT.md). Node 24 gives other last bits by itself.
import assert from 'node:assert/strict';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { build, OUT, ROOT } from './build.mjs';

if (!process.version.startsWith('v22.')) throw new Error(`Run this with Node 22, not ${process.version}: its maths is the reference.`);
await build();
const { setNodePublicDir } = await import(pathToFileURL(join(OUT, 'assets.mjs')).href);
setNodePublicDir(join(ROOT, 'public')); // a bundle looks for it beside itself, and without it the ground is made up
const { codec, session, start, waitFor } = await import('./support.mjs');
const { demoScenario, pointIgnition } = await import(pathToFileURL(join(OUT, 'scenarios.mjs')).href);

const [tier = 'fast', extentArg = '6000', runArg = '900', threads = '1'] = process.argv.slice(2);
const extent = Number(extentArg);
const runS = Number(runArg);
const back = Math.floor(runS / 3 / 60) * 60;

const { context: _context, ...scenario } = await demoScenario({ startCivil: [2025, 12, 20, 14], extent, tier, duration: Math.max(3600, runS) });
assert.match(scenario.terrain.source, /bundled demo 'katoomba'/, 'the ground is the real one');
const init = codec.encodeMessage({ type: 'init', scenario });

async function play(which) {
  const after = [];
  const h = await start({ after: (f) => after.push(f) }, { engine: 'worker', minSnapshotWallMs: 0, maxSessions: 1, ...(which === 'cs' ? { threads: Number(threads) } : {}) }, which);
  try {
    const p = await session(h);
    const said = [];
    let status = null;
    let closed = null;
    p.closed.then((c) => (closed = c));
    const read = (async () => {
      for (;;) {
        const m = codec.decodeMessage(new Uint8Array((await p.next(600_000)).data));
        if (m.type === 'status') status = m;
        else said.push(m);
      }
    })();
    read.catch(() => undefined);
    const until = (test, what) =>
      waitFor(() => {
        const error = said.find((m) => m.type === 'error');
        if (error || closed) throw new Error(`${which}: ${error ? error.message : `closed with ${closed.code} ${closed.reason}`}`);
        return test();
      }, `${what} on the ${which} host`, 380_000);
    const count = (type) => said.filter((m) => m.type === type).length;
    const idleAt = (t) => status && !status.running && Math.abs(status.time - t) < 1e-6;
    const command = (m) => {
      status = null;
      p.command(m);
    };
    const t0 = performance.now();
    p.send(init);
    // The full-physics tiers let the air settle first and then send a second picture; the fast one has nothing to settle.
    await until(() => count('snapshot') === (tier === 'fast' ? 1 : 2), 'the first pictures');
    const ready = performance.now();
    command({ type: 'ignite', ignition: pointIgnition('escarpment', -extent / 3, extent / 10, 0, 60) });
    command({ type: 'run', until: runS });
    await until(() => idleAt(runS), 'the end of the run');
    const ran = performance.now();
    command({ type: 'rewind', time: back });
    await until(() => count('rewound') === 1 && idleAt(back), 'the end of the rewind');
    command({ type: 'edit', time: back, edit: { kind: 'windDirection', id: 'turn', dir: 200, time: back } });
    command({ type: 'run', until: back + 300 });
    await until(() => idleAt(back + 300), 'the end of the second run');
    p.command({ type: 'explain', x: -extent / 3, y: extent / 10, reqId: 7 });
    await until(() => count('explain') === 1, 'the explanation');
    console.log(`${which}: ready after ${Math.round(ready - t0)} ms, ${runS} s of fire in ${Math.round(ran - ready)} ms, ${said.length} messages`);
    return said;
  } finally {
    for (const f of after) await f();
  }
}

const LEFT_OUT = new Set(['snapshot.engine', 'snapshot.stats.msPerSimMinute']);
let values = 0;
/** The path and the two values of the first difference, or null. */
function difference(a, b, path) {
  if (LEFT_OUT.has(path)) return null;
  if (ArrayBuffer.isView(a) || ArrayBuffer.isView(b)) {
    if (a?.constructor !== b?.constructor || a.length !== b.length) return `${path}: ${a?.constructor.name}(${a?.length}) and ${b?.constructor.name}(${b?.length})`;
    values += a.length;
    for (let i = 0; i < a.length; i++) if (!Object.is(a[i], b[i])) return `${path}[${i}]: ${a[i]} and ${b[i]}`;
    return null;
  }
  if (a !== null && b !== null && typeof a === 'object' && typeof b === 'object' && Array.isArray(a) === Array.isArray(b)) {
    for (const k of new Set([...Object.keys(a), ...Object.keys(b)])) {
      const d = k in a === k in b ? difference(a[k], b[k], path ? `${path}.${k}` : k) : `${path}.${k}: only on one side`;
      if (d) return d;
    }
    return null;
  }
  values++;
  return Object.is(a, b) ? null : `${path}: ${JSON.stringify(a)} and ${JSON.stringify(b)}`;
}

const node = await play('node');
const cs = await play('cs');
assert.deepEqual(cs.map((m) => `${m.type} ${m.snapshot?.time ?? m.time ?? ''}`), node.map((m) => `${m.type} ${m.snapshot?.time ?? m.time ?? ''}`), 'the messages and their times');
node.forEach((m, i) => {
  const d = difference(m, cs[i], '');
  assert.equal(d, null, `message ${i} (${m.type} ${m.snapshot?.time ?? ''}), node and cs: ${d}`);
});
const last = node.findLast((m) => m.type === 'snapshot').snapshot;
assert.ok(last.stats.burntAreaHa > 0, 'the fire burns');
console.log(`EQUAL: ${tier}, ${extent} m, ${node.length} messages, ${values} values; ${last.stats.burntAreaHa} ha burnt at the end; ground: ${scenario.terrain.source}`);
process.exit(0);
