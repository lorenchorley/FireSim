// Table of the runs with the test rules D and E (EVIDENCE.md, section 5).
//   node studies/cliff-effect/scripts/evidence-runs.mjs <runs folder> <out.csv>
import { readdirSync, readFileSync, writeFileSync } from 'node:fs';
const [dir, out] = process.argv.slice(2);
const runs = readdirSync(dir).filter((f) => f.endsWith('.json')).map((f) => JSON.parse(readFileSync(`${dir}/${f}`, 'utf8')));
runs.sort((a, b) => (a.id < b.id ? -1 : 1));
writeFileSync(out, `id,site,start,wind,embers,treatment,seed,area_60min_ha,area_end_ha,arrival_300m_s,above_cliff_s,first_edge_s,burnt_cells_on_todays_walls\n${runs.map((r) => [r.id, r.site, r.start, r.wind, r.embers ? 'on' : 'off', r.treatment, r.seed, r.areaHa[5], r.areaHa.at(-1), r.pointS[1] ?? '', r.crossS ?? '', r.edgeS ?? '', r.burntOnTodaysWalls].join(',')).join('\n')}\n`);
const mean = (v) => v.reduce((a, b) => a + b, 0) / v.length;
const ts = [...new Set(runs.map((r) => r.treatment))].sort();
console.log(`${runs.length} runs\n| Site, start, wind, embers | ${ts.map((t) => `area ${t}`).join(' | ')} | ${ts.map((t) => `300 m ${t}`).join(' | ')} | ${ts.map((t) => `above ${t}`).join(' | ')} |\n|${'---|'.repeat(1 + 3 * ts.length)}`);
for (const g of [...new Set(runs.map((r) => `${r.site} ${r.start}, ${r.wind}, ${r.embers ? 'on' : 'off'}`))].sort()) {
  const of = (t) => runs.filter((r) => `${r.site} ${r.start}, ${r.wind}, ${r.embers ? 'on' : 'off'}` === g && r.treatment === t);
  const area = ts.map((t) => { const v = of(t).map((r) => r.areaHa.at(-1)); return `${Math.round(mean(v))} (${Math.round(Math.min(...v))}-${Math.round(Math.max(...v))})`; });
  const arr = ts.map((t) => { const v = of(t).map((r) => r.pointS[1]); const k = v.filter((x) => x !== null).length; return k === 0 ? 'never' : `${k < v.length ? '≥ ' : ''}${Math.round(mean(v.map((x) => x ?? 7200)) / 60)}${k < v.length ? ` (${k}/${v.length})` : ''}`; });
  const ab = ts.map((t) => { const v = of(t); return `${v.filter((r) => r.crossS !== null).length}/${v.length}`; });
  console.log(`| ${g} | ${area.join(' | ')} | ${arr.join(' | ')} | ${ab.join(' | ')} |`);
}
