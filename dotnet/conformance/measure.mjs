// What one session of the C# engine costs in memory: desktop/measureSession.ts with the same scenarios. For the TypeScript
// engine run `node desktop/measure.mjs` with the same arguments: the readings have the same labels.
//
//   $NODE22 conformance/measure.mjs EXTENT_M fast|standard|high RUN_TO_S [CELL_M]      (build conformance/Launcher in Release first)
import { spawnSync } from 'node:child_process';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { build, OUT, ROOT } from './build.mjs';

const [extentArg, tier, runArg, cellArg] = process.argv.slice(2);
const extent = Number(extentArg);
if (!(extent > 0) || !['fast', 'standard', 'high'].includes(tier) || !(Number(runArg) > 0)) {
  console.error('usage: node conformance/measure.mjs EXTENT_M fast|standard|high RUN_TO_S [CELL_M]');
  process.exit(2);
}
await build();
const load = (name) => import(pathToFileURL(join(OUT, `${name}.mjs`)).href);
const { setNodePublicDir } = await load('assets');
setNodePublicDir(join(ROOT, 'public'));
const { encodeMessage } = await load('codec');
const { demoScenario, pointIgnition, syntheticScenario, withIgnitions } = await load('scenarios');
const { context: _context, ...scenario } = cellArg
  ? syntheticScenario({ extent, cellSize: Number(cellArg), duration: 3600, ignitions: [pointIgnition('a', -extent / 6, 0, 0, 60)], options: { snapshotInterval: 60, tier, maxEmbers: 2000, seed: 11 } })
  : withIgnitions(await demoScenario({ startCivil: [2025, 12, 20, 14], extent, tier, duration: 3600 }), [pointIgnition('escarpment', -extent / 3, 900, 0, 60)], { snapshotInterval: 60, tier, seed: 11 });
const grid = scenario.terrain.grid;
console.log(JSON.stringify({ extent, tier, fire: `${grid.nx}x${grid.ny} @ ${grid.cellSize} m`, ground: scenario.terrain.source }));
const folder = mkdtempSync(join(tmpdir(), 'conf-measure-'));
try {
  const file = join(folder, 'init.bin');
  writeFileSync(file, encodeMessage({ type: 'init', scenario }));
  const run = spawnSync('dotnet', [join(ROOT, 'dotnet/conformance/Launcher/bin/Release/net11.0/Conformance.Launcher.dll'), 'measure', file, runArg, process.env.THREADS ?? '1'], { stdio: 'inherit' });
  process.exitCode = run.status ?? 1;
} finally {
  rmSync(folder, { recursive: true, force: true });
}
