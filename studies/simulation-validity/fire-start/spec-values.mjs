// The table of values of SPEC-FOR-CSHARP.md, printed from the patched TypeScript functions.
//   node studies/simulation-validity/fire-start/spec-values.mjs   (with fire-start-rule.patch applied)
import { createServer } from 'vite';
import { fileURLToPath } from 'node:url';

const root = fileURLToPath(new URL('../../../', import.meta.url));
const server = await createServer({ root, configFile: false, logLevel: 'error', appType: 'custom', server: { middlewareMode: true, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true, include: [] } });
const { growthRate, headStart, shareOf } = await server.ssrLoadModule('/src/fire/spread/math.ts');
const NAME = { 1: 'forest', 2: 'grass', 3: 'heath', 4: 'pine' };
// family, U10 km/h, WRF, moisture %, fine load t/ha, W m, minutes after ignition, eruptive
const CASES = [
  [2, 20, 1, 6, 4, 0, 0], [2, 20, 1, 6, 4, 0, 5], [2, 20, 1, 6, 4, 0, 10], [2, 20, 1, 6, 4, 30, 0], [2, 20, 1, 6, 4, 50, 0], [2, 20, 1, 6, 4, 50, 2], [2, 20, 1, 6, 4, 200, 0], [2, 60, 1, 6, 4, 50, 0], [2, 90, 1, 6, 4, 50, 0],
  [1, 10, 3, 6, 10, 0, 10], [1, 10, 3, 6, 15, 0, 10], [1, 10, 3, 10, 15, 0, 10], [1, 20, 3, 6, 15, 0, 10], [1, 40, 3, 6, 15, 0, 10], [1, 40, 3, 6, 15, 0, 10, true], [1, 20, 3, 6, 15, 20, 0], [1, 20, 3, 6, 15, 50, 0], [1, 20, 3, 6, 15, 20, 5],
  [3, 25, 1.2, 8, 10, 0, 10], [3, 25, 1.2, 8, 10, 10, 0], [3, 25, 1.2, 8, 10, 20, 0], [3, 25, 1.2, 8, 10, 30, 0], [3, 25, 1.2, 8, 10, 50, 0],
  [4, 25, 3, 8, 10, 0, 10], [4, 25, 3, 8, 10, 20, 0], [4, 25, 3, 8, 10, 50, 0],
];
console.log('| # | Family | U10 (km/h) | WRF | Moisture (%) | Fine load (t/ha) | W (m) | Eruptive | t (min) | k (1/min) | G0 | b at t |\n|---|---|---|---|---|---|---|---|---|---|---|---|');
CASES.forEach(([f, u, wrf, m, load, w, t, er = false], i) => {
  const k = growthRate(f, u, wrf, m, load, er);
  const g0 = headStart(f, w, u, k);
  console.log(`| ${i + 1} | ${NAME[f]} | ${u} | ${wrf} | ${m} | ${load} | ${w} | ${er ? 'yes' : 'no'} | ${t} | ${k.toFixed(6)} | ${g0.toFixed(6)} | ${shareOf(g0 + k * t).toFixed(6)} |`);
});
await server.close();
