// One timed piece of a recorded run in Node: the twin of Program.cs. Bundled by perf.mjs with the repository's Vite.
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import type { ScenarioData } from '../../src/core/types';
import { decodeMessage } from '../../src/sim/remote/codec';
import { Simulation } from '../../src/sim/simulation';

const [dir, to] = process.argv.slice(2) as [string, string];
const bytes = readFileSync(join(dir, 'init.bin'));

const statusMb = (key: string): number => {
  const m = new RegExp(`^${key}:\\s+(\\d+)`, 'm').exec(readFileSync('/proc/self/status', 'utf8'));
  return Number(m?.[1] ?? NaN) / 1024;
};

const passes: unknown[] = [];
let memory: unknown;
for (let pass = 0; pass < 2; pass++) {
  const init = decodeMessage(bytes) as { type: 'init'; scenario: ScenarioData };
  let pictures = 0;
  const t0 = performance.now();
  const sim = new Simulation(init.scenario, { minSnapshotWallMs: 0, hooks: { snapshot: () => void pictures++ } });
  sim.snapshot();
  sim.spinUp();
  const startMs = performance.now() - t0;
  const t1 = performance.now();
  sim.advance(Number(to));
  const runMs = performance.now() - t1;
  sim.emitRunEnd();
  passes.push({ startMs, runMs, simS: sim.time, pictures, modules: sim.perf().modules });
  const u = process.memoryUsage();
  memory ??= { rssMb: statusMb('VmRSS'), peakMb: statusMb('VmHWM'), heapMb: (u.heapUsed + u.arrayBuffers) / 1048576 };
}
console.log(JSON.stringify({ passes, memory }));
