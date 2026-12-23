// Puts the five sets of compare-runs.mjs together: writes level2.csv and prints the tables of RESULTS.md.
//   node studies/simulation-validity/annaburroo/report-runs.mjs <folder with main.csv, cell20.csv, cell30.csv, nobuild.csv, ownload.csv>
import { readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { measures, readFires, tableHead, tableRow } from './stats.mjs';

const dir = process.argv[2];
if (!dir) throw new Error('usage: report-runs.mjs <folder with the CSV files of the sets>');
const SETS = { main: '**10 m cells (the mark applies here)**', cell20: '20 m cells', cell30: '30 m cells', nobuild: '10 m cells, no build-up', ownload: '10 m cells, state chosen by FireSim from the load' };
const fires = readFires();
const runs = {};
for (const s of Object.keys(SETS)) {
  const [head, ...rows] = readFileSync(join(dir, `${s}.csv`), 'utf8').trim().split('\n').map((l) => l.split(','));
  runs[s] = new Map(rows.map((r) => [r[0], Object.fromEntries(head.map((h, i) => [h, i < 2 ? r[i] : Number(r[i])]))]));
  if (runs[s].size !== fires.length) throw new Error(`${s}: ${runs[s].size} fires, wanted ${fires.length}`);
}
const whole = (f) => f.d_end_m / f.t_end_s;
const near = (f) => f.ros_ms >= 0.9 * f.rss_ms;
const row = (name, s, col, obs, keep = () => true) => tableRow(name, measures(fires.filter(keep).map((f) => [runs[s].get(f.fire)[col], obs(f)])));
console.log('Whole-fire speed\n' + tableHead);
for (const [s, name] of Object.entries(SETS)) console.log(row(name, s, 'mean_ms', whole));
console.log(row('10 m cells, near-steady fires', 'main', 'mean_ms', whole, near));
console.log(row('10 m cells, line of 100 m or more', 'main', 'mean_ms', whole, (f) => f.line_m >= 100));
console.log('\nSpeed in the second half, against the observed speed\n' + tableHead);
for (const [s, name] of Object.entries(SETS)) console.log(row(name.replaceAll('**', '').replace(' (the mark applies here)', ''), s, 'late_ms', (f) => f.ros_ms));
const med = (v) => v.sort((a, b) => a - b)[v.length >> 1];
console.log('\nMiddle value of simulated / measured whole-fire speed:', Object.keys(SETS).map((s) => `${s} ${med(fires.map((f) => runs[s].get(f.fire).mean_ms / whole(f))).toFixed(2)}`).join(', '));
const w = fires.map((f) => runs.main.get(f.fire).run_wind_ms / f.wind10_ms);
console.log(`10 m wind in the run / wind given: ${Math.min(...w).toFixed(3)} to ${Math.max(...w).toFixed(3)}`);
const cols = Object.keys(SETS);
writeFileSync(new URL('./level2.csv', import.meta.url), `fire,whole_fire_ms,ros_ms,${cols.map((s) => `${s}_ms`).join(',')},${cols.map((s) => `${s}_late_ms`).join(',')}\n${fires.map((f) =>
  [f.fire, whole(f).toFixed(3), f.ros_ms, ...cols.map((s) => runs[s].get(f.fire).mean_ms.toFixed(3)), ...cols.map((s) => runs[s].get(f.fire).late_ms.toFixed(3))].join(',')).join('\n')}\n`);
