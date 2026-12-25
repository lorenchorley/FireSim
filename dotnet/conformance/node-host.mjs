// Starts the Node host for the conformance run. argv[2]: the options as JSON. Prints "READY {port, token}", then the host's
// log as "LOG ..." lines; "close" on stdin stops it.
import { createInterface } from 'node:readline';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { OUT } from './build.mjs';
import { fakeEngines } from './fake-engine.mjs';

const load = (name) => import(pathToFileURL(join(OUT, `${name}.mjs`)).href);
const { startHost } = await load('server');
const { workerEngines } = await load('engine');
const { OpenTokens } = await load('openToken');

const { engine, maxSessionBytes, minSnapshotWallMs, openToken, ...options } = JSON.parse(process.argv[2]);
const say = (line) => process.stdout.write(`LOG ${line}\n`);
const openTokens = openToken ? new OpenTokens() : undefined;
const worker = { ...(maxSessionBytes === undefined ? {} : { maxSessionBytes }), ...(minSnapshotWallMs === undefined ? {} : { simulation: { minSnapshotWallMs } }) };
const host = await startHost({
  ...options,
  log: say,
  ...(openTokens ? { openTokens } : {}),
  engines: engine === 'worker' ? workerEngines(pathToFileURL(join(OUT, 'engineWorker.mjs')), worker) : fakeEngines(say),
});
process.stdout.write(`READY ${JSON.stringify({ port: host.port, token: openTokens?.issue() })}\n`);
createInterface({ input: process.stdin }).on('line', async (line) => {
  if (line === 'sessions') process.stdout.write(`LOG sessions=${host.sessions} pending=${host.pending} engines=${host.liveEngines}\n`);
  if (line !== 'close') return;
  await host.close();
  process.exit(0);
});
