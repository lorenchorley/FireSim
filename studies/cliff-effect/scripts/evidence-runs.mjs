// The runs of the proposed rule D (and of E) against today's rule A (EVIDENCE.md, section 4). A is the first study's own runs (results/runs.csv, 8 seeds);
// the A runs of this batch must be the same, or the script stops.
//   node studies/cliff-effect/scripts/evidence-runs.mjs <runs folder> <out.csv> <out.json>
import { readdirSync, readFileSync, writeFileSync } from 'node:fs';
const [dir, out, outJson] = process.argv.slice(2);
const COLS = 'id,site,start,wind,embers,treatment,seed,area_60min_ha,area_end_ha,arrival_300m_s,above_cliff_s,first_edge_s,burnt_cells_on_todays_walls'.split(',');
const read = (f) => { const [h, ...ls] = readFileSync(f, 'utf8').trim().split('\n'); const names = h.split(','); return ls.map((l) => { const v = l.split(','); return Object.fromEntries(COLS.map((c) => [c, v[names.indexOf(c)]])); }); };
const runs = readdirSync(dir).filter((f) => f.endsWith('.json')).map((f) => JSON.parse(readFileSync(`${dir}/${f}`, 'utf8'))).sort((a, b) => (a.id < b.id ? -1 : 1));
writeFileSync(out, `${COLS}\n${runs.map((r) => [r.id, r.site, r.start, r.wind, r.embers ? 'on' : 'off', r.treatment, r.seed, r.areaHa[5], r.areaHa.at(-1), r.pointS[1] ?? '', r.crossS ?? '', r.edgeS ?? '', r.burntOnTodaysWalls].join(',')).join('\n')}\n`);
const mine = read(out);
const first = read('studies/cliff-effect/results/runs.csv');
const byId = new Map(first.map((r) => [r.id, r]));
const again = mine.filter((r) => r.treatment === 'A');
for (const r of again) for (const c of COLS) if (byId.get(r.id)[c] !== r[c]) throw new Error(`${r.id}: ${c} is not what the first study had`);
const all = [...first.filter((r) => r.treatment === 'A'), ...mine.filter((r) => r.treatment !== 'A')];

const mean = (v) => v.reduce((a, b) => a + b, 0) / v.length;
const area = (r) => +r.area_end_ha, arr = (r) => (r.arrival_300m_s === '' ? 7200 : +r.arrival_300m_s) / 60;
const groups = [];
for (const g of [...new Set(all.map((r) => `${r.site} ${r.start}, wind ${r.wind}, embers ${r.embers}`))].sort()) {
  const of = (t) => all.filter((r) => `${r.site} ${r.start}, wind ${r.wind}, embers ${r.embers}` === g && r.treatment === t);
  const A = of('A'), D = of('D'), E = of('E');
  if (!D.length) continue;
  const s = (v) => ({ n: v.length, areaHa: +mean(v.map(area)).toFixed(1), areaMin: Math.min(...v.map(area)), areaMax: Math.max(...v.map(area)), arrivalMin: +mean(v.map(arr)).toFixed(1), reached300m: v.filter((r) => r.arrival_300m_s !== '').length, aboveCliff: v.filter((r) => r.above_cliff_s !== '').length });
  const row = { group: g, A: s(A), D: s(D), ...(E.length ? { E: s(E) } : {}) };
  // Fewer seeds than the first study, so its test is not applied. "Apart": the ranges of the seeds do not overlap.
  row.areaRatio = +(row.D.areaHa / row.A.areaHa).toFixed(2);
  row.apart = row.D.areaMin > row.A.areaMax || row.D.areaMax < row.A.areaMin;
  groups.push(row);
}
writeFileSync(outJson, `${JSON.stringify({ runsHere: runs.length, runsOfToday: 'results/runs.csv', repeatedAndIdentical: again.length, groups }, null, 1)}\n`);
const cell = (q) => (q ? `${Math.round(q.areaHa)} (${Math.round(q.areaMin)}-${Math.round(q.areaMax)}) | ${q.aboveCliff}/${q.n}` : '- | -');
console.log(`${runs.length} runs, ${again.length} of today's rule repeated and identical\n| Start | Area, today (ha) | above the cliff | Area, proposed (ha) | above | times | apart | Area, E (ha) | above |\n|---|---|---|---|---|---|---|---|---|`);
for (const g of groups) console.log(`| ${g.group} | ${cell(g.A)} | ${cell(g.D)} | ${g.areaRatio} | ${g.apart ? 'yes' : 'no'} | ${cell(g.E)} |`);
