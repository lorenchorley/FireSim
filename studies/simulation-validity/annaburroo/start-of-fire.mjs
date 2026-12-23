// Added after the result, only to describe it (no mark): how fast did the real fires speed up, and how fast does FireSim's rule?
//   node start-of-fire.mjs <folder with Burn_Period_Data.csv of the CSIRO collection>
// For each interval between two mapped edges: its speed / the mean observed speed of that fire, grouped by the time since ignition.
// FireSim's rule (src/fire/spread/params.ts, build): 1 − (1 − L/500) e^(−0.115 t), t in minutes, L the line length in m, at the same times.
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { readFires } from './stats.mjs';

const [head, ...rows] = readFileSync(join(process.argv[2], 'Burn_Period_Data.csv'), 'utf8').replace(/^\uFEFF/, '').trim().split(/\r?\n/).map((l) => l.split(','));
const at = (r, k) => Number(r[head.indexOf(k)]);
const fires = new Map(readFires().map((f) => [f.fire, f]));
const all = rows.filter((r) => fires.has(r[0])).map((r) => {
  const f = fires.get(r[0]);
  const t = at(r, 'MidTime');
  return { t, real: at(r, 'ROS.ms') / f.ros_ms, rule: 1 - (1 - Math.min(0.9, f.line_m / 500)) * Math.exp((-0.115 * t) / 60) };
});
const med = (v) => v.sort((a, b) => a - b)[v.length >> 1].toFixed(2);
console.log('| Time since ignition (s) | Intervals | Real fires: speed / mean speed of the fire (middle value) | FireSim rule: share of full speed (middle value) |\n|---|---|---|---|');
for (const [a, b] of [[0, 20], [20, 40], [40, 60], [60, 90], [90, 120], [120, 180], [180, 400]]) {
  const g = all.filter((x) => x.t >= a && x.t < b);
  console.log(`| ${a} to ${b} | ${g.length} | ${med(g.map((x) => x.real))} | ${med(g.map((x) => x.rule))} |`);
}
