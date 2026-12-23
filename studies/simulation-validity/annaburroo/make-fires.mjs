// Builds fires.csv, the small table of values that the comparison uses, from the CSV files of the CSIRO collection.
//
//   node make-fires.mjs <folder with Plot_Average_Data.csv and Burn_Period_Data.csv>
//
// Data: Gould, Jim; Gomes Da Cruz, Miguel; Sullivan, Andrew (2023): 1986 Annaburroo Experimental Grassland Fire Data.
// v3. CSIRO. Data Collection. https://doi.org/10.25919/ycd3-w209 (CC BY 4.0). The collection itself is not in this repository.
// It makes no prediction: METHOD.md says what each column feeds.
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const dir = process.argv[2];
if (!dir) throw new Error('usage: make-fires.mjs <folder with the CSV files>');
const read = (name) => {
  const [head, ...rows] = readFileSync(join(dir, name), 'utf8').replace(/^\uFEFF/, '').trim().split(/\r?\n/).map((l) => l.split(',').map((c) => c.trim()));
  return rows.map((r) => Object.fromEntries(head.map((h, i) => [h, r[i]])));
};
const num = (s) => (s === undefined || s === '' || s === 'NA' ? NaN : Number(s));
const plots = read('Plot_Average_Data.csv');
const periods = read('Burn_Period_Data.csv');
const byFire = Map.groupBy(periods, (r) => r.FireID);

const out = [];
const left = [];
for (const p of plots) {
  const b = byFire.get(p.FireID) ?? [];
  const need = { wind: num(p['10mWind.ms']), moisture: num(p['DFMC.%']), curing: num(p['Cure.%']), speed: num(p['ROS.ms']), line: num(p['IgnLnght.m']) };
  const missing = Object.entries(need).filter(([, v]) => !Number.isFinite(v)).map(([k]) => k);
  if (!b.length) missing.push('period rows');
  if (missing.length) {
    left.push(`${p.FireID} (${missing.join(', ')})`);
    continue;
  }
  const last = b.reduce((x, y) => (num(y.TimeSinceIgn) > num(x.TimeSinceIgn) ? y : x));
  const notes = [];
  // Rule: the two tables give the same moisture. Where they differ by more than 1 point, the period value is taken.
  let moisture = need.moisture;
  const mP = num(b[0]['DFMC.%']);
  if (Math.abs(mP - moisture) > 1) {
    notes.push(`moisture ${moisture} in the plot table and ${mP} in the period table`);
    moisture = mP;
  }
  const tP = b[0].FuelTreat;
  if ((tP[1] === '1') !== (p.FuelTreat[1] === '1')) notes.push(`treatment ${tP} in the period table`);
  out.push([
    p.FireID, last['Date.yymmdd'], p.FuelTreat, p.FuelTreat[1] === '1' ? 'natural' : 'grazed', need.wind, moisture, need.curing, num(b[0]['Cure.%']),
    num(p['FuelLoad.kgm2']), num(p['FuelHt.m']), num(p['Temp.C']), num(p['RH.%']), need.line, need.speed, num(p['RSS.ms']),
    num(last.TimeSinceIgn), num(last['CumDist.m']), notes.join('; '),
  ].join(','));
}
const head = 'fire,date_yymmdd,treatment,state,wind10_ms,moisture_pct,curing_pct,curing_period_pct,load_kgm2,height_m,temp_c,rh_pct,line_m,ros_ms,rss_ms,t_end_s,d_end_m,note';
writeFileSync(join(dirname(fileURLToPath(import.meta.url)), 'fires.csv'),
  `# Gould, Jim; Gomes Da Cruz, Miguel; Sullivan, Andrew (2023): 1986 Annaburroo Experimental Grassland Fire Data. v3. CSIRO. https://doi.org/10.25919/ycd3-w209 (CC BY 4.0). A selection of the published values; see METHOD.md.\n${head}\n${out.join('\n')}\n`);
const noPlot = [...byFire.keys()].filter((f) => !plots.some((p) => p.FireID === f));
console.log(`${plots.length} fires in the plot table, ${out.length} used, left out: ${left.join('; ')}`);
console.log(`${noPlot.length} fires only in the period table: ${noPlot.join(' ')}`);
