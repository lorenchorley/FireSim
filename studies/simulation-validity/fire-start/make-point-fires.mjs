// Makes point-fires.csv: the fires of the CSIRO collection that were lit at one point (METHOD.md section 3).
//   node make-point-fires.mjs <folder with Burn_Period_Data.csv>
import { readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

const [head, ...rows] = readFileSync(join(process.argv[2], 'Burn_Period_Data.csv'), 'utf8').replace(/^\uFEFF/, '').trim().split(/\r?\n/).map((l) => l.split(','));
const at = (r, k) => (r[head.indexOf(k)] === 'NA' || r[head.indexOf(k)] === '' ? NaN : Number(r[head.indexOf(k)]));
const mean = (v) => { const w = v.filter(Number.isFinite); return w.length ? w.reduce((a, b) => a + b, 0) / w.length : NaN; };
const WINDS = ['NE2mWind.ms', 'NW2mWind.ms', 'SW2mWind.ms', 'SE2mWind.ms'];
const fires = new Map();
for (const r of rows) if (at(r, 'IgnLngth.m') === 0) fires.set(r[0], [...(fires.get(r[0]) ?? []), r]);
const out = [];
for (const [fire, rs] of [...fires].sort((a, b) => (a[0] < b[0] ? -1 : 1))) {
  const last = rs.reduce((a, b) => (at(b, 'TimeSinceIgn') > at(a, 'TimeSinceIgn') ? b : a));
  const u2 = mean(rs.flatMap((r) => WINDS.map((k) => at(r, k))));
  const treat = rs[0][head.indexOf('FuelTreat')];
  const v = {
    fire, treatment: treat, state: treat.endsWith('1') ? 'natural' : 'grazed', wind10_ms: 1.25 * u2, moisture_pct: mean(rs.map((r) => at(r, 'DFMC.%'))), curing_pct: mean(rs.map((r) => at(r, 'Cure.%'))),
    load_kgm2: mean(rs.map((r) => at(r, 'FuelLoad.kgm2'))), temp_c: mean(rs.map((r) => at(r, 'Temp.C'))), rh_pct: mean(rs.map((r) => at(r, 'RH.%'))), line_m: 0,
    t_end_s: at(last, 'TimeSinceIgn'), d_end_m: at(last, 'CumDist.m'),
  };
  const missing = Object.entries(v).filter(([, x]) => typeof x === 'number' && !Number.isFinite(x)).map(([k]) => k);
  if (missing.length || !(v.t_end_s > 0) || !(v.d_end_m > 0)) { console.log(`left out: ${fire}, missing ${missing.join(' ')}`); continue; }
  out.push(Object.values(v).map((x) => (typeof x === 'number' ? Number(x.toFixed(3)) : x)).join(','));
}
writeFileSync(new URL('./point-fires.csv', import.meta.url), '# Gould, Jim; Gomes Da Cruz, Miguel; Sullivan, Andrew (2023): 1986 Annaburroo Experimental Grassland Fire Data. v3. CSIRO. https://doi.org/10.25919/ycd3-w209 (CC BY 4.0). Means of the published rows; the 10 m wind is 1.25 times the 2 m wind; see METHOD.md.\n'
  + `fire,treatment,state,wind10_ms,moisture_pct,curing_pct,load_kgm2,temp_c,rh_pct,line_m,t_end_s,d_end_m\n${out.join('\n')}\n`);
console.log(`${out.length} fires`);
