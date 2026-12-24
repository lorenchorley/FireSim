// The guards in front of the simulation, on the session's own thread: the Node host with its real worker, Fs.Host with its
// session thread and a simulation that only takes what passes.
import assert from 'node:assert/strict';
import { pathToFileURL } from 'node:url';
import { join } from 'node:path';
import { test } from 'node:test';
import { OUT } from './build.mjs';
import { session, start } from './support.mjs';

const MIB = 1024 * 1024;
const TOO_BIG = "This scenario is too big for the desktop's free memory.";
const TOO_MANY_EMBERS = 'The desktop does not have the memory for that many embers.';
const { syntheticScenario } = await import(pathToFileURL(join(OUT, 'scenarios.mjs')).href);

const header = (json) => {
  const bytes = Buffer.from(json);
  const out = Buffer.alloc(Math.ceil((4 + bytes.length) / 8) * 8);
  out.writeUInt32LE(bytes.length, 0);
  bytes.copy(out, 4);
  return out;
};
const worker = async (t, options) => session(await start(t, { engine: 'worker', ...options }));
const nextError = async (p) => {
  for (;;) {
    const m = await p.message();
    if (m.type === 'error') return m.message;
  }
};

test('W01 a frame that is not one is answered with an error sentence, and the session stays', async (t) => {
  const p = await worker(t);
  const cases = [
    [Buffer.from([1, 2, 3]), 'The frame is too short.'],
    [Buffer.from([255, 0, 0, 0, 1, 2]), 'The frame is shorter than its header says.'],
    [header('{nope'), 'The frame header is not valid JSON.'],
    [header('[1]'), 'The frame is not a message.'],
    [header('{"type":1}'), 'The frame is not a message.'],
    [header('{"type":"x","__proto__":{}}'), 'The frame has a "__proto__" field.'],
    [header(`{"type":"x","a":${'['.repeat(200)}${']'.repeat(200)}}`), 'The frame is nested too deeply.'],
    [header('{"type":"x","a":{"$num":"1"}}'), 'The frame has a malformed number.'],
    [header('{"type":"x","a":{"$ta":"f16","o":0,"n":0}}'), 'The frame has a malformed typed array.'],
    [header('{"type":"x","a":{"$ta":"u8","o":0,"n":99}}'), 'A typed array of the frame lies outside its body.'],
    [Buffer.concat([header('{"type":"x","a":{"$ta":"u8","o":0,"n":8},"b":{"$ta":"u8","o":0,"n":8}}'), Buffer.alloc(16)]), 'Two typed arrays of the frame share bytes.'],
  ];
  for (const [frame, sentence] of cases) {
    p.send(frame);
    assert.equal(await nextError(p), `The desktop could not read a message: ${sentence}`);
  }
});

test('W02 more than 4096 typed arrays, or a header of more than 8 MiB, are refused', async (t) => {
  const p = await worker(t);
  p.send(header(`{"type":"init","scenario":[${new Array(4097).fill('{"$ta":"u8","o":0,"n":0}').join(',')}]}`));
  assert.equal(await nextError(p), 'The desktop could not read a message: The frame has more than 4096 typed arrays.');
  p.send(header(`{"type":"x","pad":"${'x'.repeat(8 * MIB)}"}`));
  assert.equal(await nextError(p), 'The desktop could not read a message: The frame header is larger than 8388608 bytes.');
});

test('W03 until an init, only an init is taken, and this is said once', async (t) => {
  const h = await start(t, { engine: 'worker' });
  const p = await session(h);
  p.command({ type: 'run', until: 600 });
  p.command({ type: 'pause' });
  p.send(header('{"type":"x"}'.replace('x', 'x')));
  p.send(Buffer.from([1]));
  await nextError(p);
  await h.log(`session ${p.welcome.session}: dropped a "run" message that came before init (until init, only init is taken)`);
  assert.equal(h.logs.filter((l) => l.includes('came before init')).length, 1);
});

test('W04 a scenario too big for a session is refused before it is built', async (t) => {
  const h = await start(t, { engine: 'worker', maxSessionBytes: 100 * MIB });
  const p = await session(h);
  const grid = { nx: 600, ny: 600, cellSize: 10 };
  p.command({ type: 'init', scenario: { extent: 6000, terrain: { grid }, fuel: { grid }, options: { maxEmbers: 1000 } } });
  assert.equal(await nextError(p), TOO_BIG);
  await h.log(`session ${p.welcome.session}: refused a scenario: about 1,286 MiB expected, 100 MiB allowed for a session (--max-session-mib)`);
});

test('W05 a size that is not a number to trust is refused', async (t) => {
  const h = await start(t, { engine: 'worker', maxSessionBytes: 3072 * MIB });
  const p = await session(h);
  const grid = { nx: 200, ny: 200, cellSize: 30 };
  p.command({ type: 'init', scenario: { extent: '120000', terrain: { grid }, fuel: { grid } } });
  assert.equal(await nextError(p), TOO_BIG);
  p.command({ type: 'init', scenario: { extent: 6000, terrain: { grid }, fuel: { grid }, terrainHiRes: { grid: { nx: 20000, ny: 20000, cellSize: 10 }, elevation: new Float32Array(4) } } });
  assert.equal(await nextError(p), TOO_BIG);
  await h.log('refused a scenario: a size in it that is not a number to trust');
});

test('W06 an ember budget that does not fit a running session is refused', async (t) => {
  const h = await start(t, { engine: 'worker', maxSessionBytes: 600 * MIB });
  const p = await session(h);
  p.command({ type: 'init', scenario: syntheticScenario({ extent: 2400 }) });
  p.command({ type: 'setOption', key: 'maxEmbers', value: 4_000_000 });
  assert.equal(await nextError(p), TOO_MANY_EMBERS);
  await h.log(`session ${p.welcome.session}: refused an ember budget above what a session may use`);
});
