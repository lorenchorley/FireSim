// What a simulation costs in memory inside the application (LocalEngine and SimSession, no host), several one after the other.
//
//   $NODE22 conformance/app.mjs katoomba30|synthetic10 fast|standard|high RUN_TO_S [SPEED] [TURNS]
//
// THREADS: threads of the engine (default 4, as the application on 5 cores or more). WEBVIEW=<Microsoft.AspNetCore.Components.WebView.dll>
// also makes the message in which a web view gets each picture. Prints one line of JSON a turn, in MiB:
// held (after a forced collection, before leaving), peak, end, left (3 s after leaving), leftHeap; and how long the thread
// of the screens did not answer (gapMs, 99 % and longest). Build conformance/Launcher in Release first.
import { spawnSync } from 'node:child_process';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { build, OUT, ROOT } from './build.mjs';

const [name, tier, runTo, speed = '180', turns = '3'] = process.argv.slice(2);
if (!['katoomba30', 'synthetic10'].includes(name) || !['fast', 'standard', 'high'].includes(tier) || !(Number(runTo) > 0)) {
  console.error('usage: node conformance/app.mjs katoomba30|synthetic10 fast|standard|high RUN_TO_S [SPEED] [TURNS]');
  process.exit(2);
}
await build();
const load = (file) => import(pathToFileURL(join(OUT, `${file}.mjs`)).href);
const { setNodePublicDir } = await load('assets');
setNodePublicDir(join(ROOT, 'public'));
const { encodeMessage } = await load('codec');
const { demoScenario, pointIgnition, syntheticScenario, withIgnitions } = await load('scenarios');
const { context: _context, ...scenario } =
  name === 'synthetic10'
    ? syntheticScenario({ extent: 6000, cellSize: 10, duration: 3600, ignitions: [pointIgnition('a', -1000, 0, 0, 60)], options: { snapshotInterval: 60, tier, maxEmbers: 2000, seed: 11 } })
    : withIgnitions(await demoScenario({ startCivil: [2025, 12, 20, 14], extent: 6000, tier, duration: 3600 }), [pointIgnition('escarpment', -2170, 900, 0, 60)], { snapshotInterval: 60, tier, seed: 11 });
const folder = mkdtempSync(join(tmpdir(), 'conf-app-'));
try {
  const file = join(folder, 'init.bin');
  writeFileSync(file, encodeMessage({ type: 'init', scenario }));
  const dll = join(ROOT, 'dotnet/conformance/Launcher/bin/Release/net11.0/Conformance.Launcher.dll');
  const run = spawnSync('dotnet', [dll, 'app', file, runTo, speed, turns, process.env.THREADS ?? '4', ...(process.env.WEBVIEW ? [process.env.WEBVIEW] : [])], { stdio: 'inherit' });
  process.exitCode = run.status ?? 1;
} finally {
  rmSync(folder, { recursive: true, force: true });
}
