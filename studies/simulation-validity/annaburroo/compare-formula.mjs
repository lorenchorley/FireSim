// Level 1 of METHOD.md: the grass formula of src/fire/models/grass.ts alone, for each fire of fires.csv.
//   node studies/simulation-validity/annaburroo/compare-formula.mjs         (from the repository root)
// Writes level1.csv and prints the table of RESULTS.md. Uses the repository's own Vite to load src/ as it is.
import { createServer } from 'vite';
import { writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { measures, readFires, tableHead, tableRow } from './stats.mjs';

const root = fileURLToPath(new URL('../../../', import.meta.url));
const server = await createServer({ root, configFile: false, logLevel: 'error', appType: 'custom', server: { middlewareMode: true, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true, include: [] } });
const { grassRos, grassStateFromLoad } = await server.ssrLoadModule('/src/fire/models/grass.ts');
await server.close();

const rows = readFires().map((f) => {
  const u = f.wind10_ms * 3.6;
  const ros = (curing, state) => grassRos(u, f.moisture_pct, curing, state, 1) / 3600;
  return {
    ...f, ownState: grassStateFromLoad(f.load_kgm2 * 10),
    formula: ros(f.curing_pct, f.state), periodCuring: ros(f.curing_period_pct, f.state), own: ros(f.curing_pct, grassStateFromLoad(f.load_kgm2 * 10)), rule20: 0.2 * f.wind10_ms,
  };
});
const near = (f) => f.ros_ms >= 0.9 * f.rss_ms;
const row = (name, pred, obs, keep = () => true) => tableRow(name, measures(rows.filter(keep).map((f) => [f[pred], f[obs]])));
console.log([
  tableHead,
  row('**Formula, observed speed (the mark applies here)**', 'formula', 'ros_ms'),
  row('Formula, authors\' steady speed', 'formula', 'rss_ms'),
  row('Formula, observed speed, near-steady fires', 'formula', 'ros_ms', near),
  row('Formula, observed speed, uncut grass', 'formula', 'ros_ms', (f) => f.state === 'natural'),
  row('Formula, observed speed, cut grass', 'formula', 'ros_ms', (f) => f.state === 'grazed'),
  row('Formula, steady speed, uncut grass', 'formula', 'rss_ms', (f) => f.state === 'natural'),
  row('Formula, steady speed, cut grass', 'formula', 'rss_ms', (f) => f.state === 'grazed'),
  row('Formula, observed speed, Eriachne', 'formula', 'ros_ms', (f) => f.treatment[0] === 'E'),
  row('Formula, observed speed, Themeda', 'formula', 'ros_ms', (f) => f.treatment[0] === 'T'),
  row('Curing of the interval table, observed speed', 'periodCuring', 'ros_ms'),
  row('Curing of the interval table, steady speed', 'periodCuring', 'rss_ms'),
  row('**Grass state chosen by FireSim from the load**, observed speed', 'own', 'ros_ms'),
  row('Grass state chosen by FireSim from the load, steady speed', 'own', 'rss_ms'),
  row('Simple rule: 20 % of the wind, observed speed', 'rule20', 'ros_ms'),
  row('Simple rule: 20 % of the wind, steady speed', 'rule20', 'rss_ms'),
].join('\n'));
const count = (s) => rows.filter((f) => f.ownState === s).length;
console.log(`\nState chosen by FireSim: natural ${count('natural')}, grazed ${count('grazed')}, eaten out ${count('eatenOut')}`);
writeFileSync(new URL('./level1.csv', import.meta.url), `fire,state,own_state,ros_ms,rss_ms,formula_ms,formula_period_curing_ms,formula_own_state_ms\n${rows.map((f) => [f.fire, f.state, f.ownState, f.ros_ms, f.rss_ms, ...[f.formula, f.periodCuring, f.own].map((x) => x.toFixed(3))].join(',')).join('\n')}\n`);
