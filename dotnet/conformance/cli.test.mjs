// The command line: what it refuses, what it says, and how it stops.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { rmSync } from 'node:fs';
import { createServer } from 'node:net';
import { join } from 'node:path';
import { test } from 'node:test';
import { cliCommand, makeDist, waitFor } from './support.mjs';

function run(t, args, { dist } = {}) {
  const app = makeDist();
  if (dist === 'none') rmSync(join(app.dist, 'index.html'));
  const [command, ...first] = cliCommand(app.dist);
  const child = spawn(command, [...first, ...args], { stdio: ['ignore', 'pipe', 'pipe'] });
  const r = { child, out: '', err: '' };
  child.stdout.on('data', (d) => (r.out += d));
  child.stderr.on('data', (d) => (r.err += d));
  r.code = new Promise((resolve) => child.on('exit', resolve));
  t.after(() => {
    if (child.exitCode === null) child.kill('SIGKILL');
    app.remove();
  });
  return r;
}

test('C01 --help lists the flags and ends with 0', async (t) => {
  const r = run(t, ['--help']);
  assert.equal(await r.code, 0);
  for (const flag of ['--port', '--lan', '--lan6', '--bind', '--code', '--max-sessions', '--open', '--name', '--allow-host', '--allow-origin', '--allow-app', '--max-frame-mib', '--max-session-mib', '--worker-heap-mib', '--help']) assert.ok(r.out.includes(flag), flag);
});

test('C02 a wrong flag ends with 2 and a sentence', async (t) => {
  for (const [args, sentence] of [
    [['--wat'], 'Unknown flag --wat.'],
    [['--port', 'abc'], '--port needs a whole number.'],
    [['--port', '65536'], '--port must be from 0 to 65535.'],
    [['--code', 'short'], '--code must be 8 to 32 letters and digits.'],
    [['--bind', 'localhost'], '--bind needs an IP address: 127.0.0.1, 0.0.0.0, ::1, :: or the address of one network interface.'],
    [['--lan', '--lan6'], '--lan, --lan6 and --bind each say where to listen: give only one of them.'],
    [['--allow-host', 'a:1'], '--allow-host needs a name of letters, digits, dots and hyphens (no port).'],
    [['--allow-origin', '*'], '--allow-origin needs an origin written exactly as'],
    [['--name', ' '], '--name needs a text.'],
  ]) {
    const r = run(t, args);
    assert.equal(await r.code, 2, args.join(' '));
    assert.ok(r.err.startsWith(sentence), `${args.join(' ')}: ${r.err.slice(0, 200)}`);
  }
});

test('C03 no built app ends with 2', async (t) => {
  const r = run(t, ['--port', '0'], { dist: 'none' });
  assert.equal(await r.code, 2);
  assert.ok(r.err.startsWith('There is no built app at '), r.err);
});

test('C04 a port in use ends with 1', async (t) => {
  const server = createServer();
  await new Promise((r) => server.listen(0, '127.0.0.1', r));
  t.after(() => server.close());
  const { port } = server.address();
  const r = run(t, ['--port', String(port)]);
  assert.equal(await r.code, 1);
  assert.equal(r.err.trim(), `Port ${port} is already in use. Pick another with --port N.`);
});

test('C05 the start says the address with the code, and SIGINT stops it with 0', async (t) => {
  const r = run(t, ['--port', '0', '--code', 'abcd2345', '--name', 'Station 3', '--max-sessions', '1', '--max-session-mib', '2048', '--allow-app']);
  await waitFor(() => r.out.includes('Ctrl+C stops it.'), `the banner ${r.out}${r.err}`, 20000);
  const lines = r.out.trim().split('\n');
  assert.equal(lines[0], 'FireSim desktop host "Station 3"');
  assert.equal(lines[1], 'Open this on this computer:');
  assert.match(lines[2], /^ {2}http:\/\/127\.0\.0\.1:\d+\/#code=ABCD2345$/);
  assert.equal(lines[3], 'Pairing code: the part of the address after #code= (the page asks for it when the address has none)');
  assert.equal(lines[4], 'Apps may connect from: https://localhost, capacitor://localhost (the code is still needed; any app with one of these origins can try it).');
  assert.equal(lines[5], 'Up to 1 simulation at once, each of at most about 2,048 MiB of memory (--max-session-mib). Ctrl+C stops it.');
  r.child.kill('SIGINT');
  assert.equal(await r.code, 0);
  assert.ok(r.out.includes('SIGINT: stopping.'), r.out);
});
