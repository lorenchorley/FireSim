// The golden of EditsTests: a recorded scenario run in Node 22 with ignitions, edits, rewinds, options and a change of
// tier. Every step is a ToWorker message, so the C# test does the same from the golden. From the repository root:
//   node dotnet/Fs.Solver.Tests/Sim/make-edits.mjs $FIX/p-katoomba3-fast/init.bin dotnet/Fs.Solver.Tests/Sim/goldens/edits-katoomba3-fast.json
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { createServer } from 'vite';

const [initPath, outPath] = process.argv.slice(2).map((p) => resolve(p));
const server = await createServer({ root: process.cwd(), configFile: false, logLevel: 'error', appType: 'custom', server: { middlewareMode: true, hmr: false } });
const load = (p) => server.ssrLoadModule(p);
const { decodeMessage, encodeMessage } = await load('/src/sim/remote/codec.ts');
const { Simulation } = await load('/src/sim/simulation.ts');
const { snapshotHash } = await load('/src/sim/testing/hash.ts');

const { scenario } = decodeMessage(readFileSync(initPath));
const [x, y] = scenario.ignitions[0].points[0];

const run = (until) => ({ type: 'run', until });
const edit = (e, time) => ({ type: 'edit', edit: e, time });
const option = (key, value) => ({ type: 'setOption', key, value });
const explain = (dx, dy, time) => ({ type: 'explain', x: x + dx, y: y + dy, reqId: 1, ...(time === undefined ? {} : { time }) });
const ops = [
  run(600),
  { type: 'ignite', ignition: { id: 'extra', kind: 'point', points: [[x + 600, y + 400]], time: 600, radius: 45, origin: 'observed' } },
  run(1200),
  edit({ kind: 'fuel', id: 'road', shape: { kind: 'circle', x: x + 250, y, radius: 180 }, setType: 'NonFuel' }, 900),
  run(1500),
  edit({ kind: 'wind', id: 'gust', x: x + 300, y: y + 100, radius: 600, speed: 11, dir: 210, time: 1500 }, 1500),
  edit({ kind: 'fuel', id: 'litter', shape: { kind: 'polygon', points: [[x - 200, y - 600], [x + 700, y - 500], [x + 300, y - 150]] }, surfaceHazardDelta: 1.5, barkHazardDelta: 1 }, 1500),
  run(2100),
  edit({ kind: 'windDirection', id: 'turn', dir: 200, time: 2400, madeAt: 2100 }, 2100),
  run(2700),
  explain(200, 0),
  explain(-400, 300, 1800),
  { type: 'rewind', time: 1000 },
  run(2400),
  { type: 'removeEdit', id: 'road' },
  run(3000),
  option('coupling', 0.5),
  run(3300),
  option('embers', false),
  run(3600),
  option('embers', true),
  option('snapshotInterval', 30),
  option('mountainPhenomena', false),
  option('maxStepS', 4),
  run(3900),
  option('maxStepS', 0),
  option('maxEmbers', 500),
  { type: 'setQuality', tier: 'standard' },
  run(4200),
  { type: 'rewind', time: 3500 },
  run(4200),
  { type: 'removeIgnition', id: 'extra' },
  run(4500),
  explain(300, 100),
  explain(900, 500, 2000),
];

const events = [];
const sim = new Simulation(scenario, {
  minSnapshotWallMs: 0,
  hooks: {
    snapshot: (s) => events.push(['snapshot', s.time, snapshotHash(s)]),
    rewound: (t) => events.push(['rewound', t, 0]),
  },
});
events.push(['snapshot', 0, snapshotHash(sim.snapshot())]);
sim.spinUp();
for (const m of ops) {
  switch (m.type) {
    case 'run': sim.advance(m.until); break;
    case 'ignite': sim.ignite(m.ignition); break;
    case 'edit': sim.edit(m.edit, m.time); break;
    case 'removeEdit': sim.removeEdit(m.id); break;
    case 'removeIgnition': sim.removeIgnition(m.id); break;
    case 'setOption': sim.setOption(m.key, m.value); break;
    case 'setQuality': sim.setQuality(m.tier); break;
    case 'rewind': sim.rewind(m.time); break;
    case 'explain': events.push(['explain', sim.time, snapshotHash(sim.explain(m.x, m.y, m.time))]); break;
  }
}
sim.emitRunEnd();
events.push(['end', sim.time, sim.isReady ? 1 : 0]);
await server.close();

mkdirSync(dirname(outPath), { recursive: true });
writeFileSync(outPath, `{"ops":${JSON.stringify(ops.map((m) => Buffer.from(encodeMessage(m)).toString('base64')))},\n"events":${JSON.stringify(events)}}\n`);
console.log(`${ops.length} steps, ${events.length} events`);
