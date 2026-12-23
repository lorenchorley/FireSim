// Step 3: applies the decision rule of METHOD.md section 6 to the runs, and writes the tables and the two figures.
//   node studies/cliff-effect/scripts/analyze.mjs <folder with the run JSON files> <results folder>
import { readFileSync, readdirSync, writeFileSync } from 'node:fs';
const [dir, out] = process.argv.slice(2);
const runs = readdirSync(dir).filter((f) => f.endsWith('.json')).map((f) => JSON.parse(readFileSync(`${dir}/${f}`, 'utf8')));
runs.sort((a, b) => (a.id < b.id ? -1 : 1));
const T = runs[0].hours * 3600;
if (runs.some((r) => r.hours * 3600 !== T || r.tier !== runs[0].tier)) throw new Error('the runs do not have one length and one air');

// ── statistics ──
const mean = (a) => a.reduce((s, v) => s + v, 0) / a.length;
const sd = (a) => (a.length < 2 ? 0 : Math.sqrt(a.reduce((s, v) => s + (v - mean(a)) ** 2, 0) / (a.length - 1)));
const pooled = (a, b) => Math.sqrt(((a.length - 1) * sd(a) ** 2 + (b.length - 1) * sd(b) ** 2) / (a.length + b.length - 2));
/** Two-sided exact permutation test of the difference of the means: every way to split the pooled values. */
function permutation(a, b) {
  const v = [...a, ...b];
  const n = a.length;
  const tot = v.reduce((s, x) => s + x, 0);
  const d0 = Math.abs(mean(a) - mean(b)) - 1e-9;
  let hit = 0;
  let all = 0;
  const go = (i, left, sum) => {
    if (left === 0) {
      all++;
      if (Math.abs(sum / n - (tot - sum) / b.length) >= d0) hit++;
      return;
    }
    for (let q = i; q <= v.length - left; q++) go(q + 1, left - 1, sum + v[q]);
  };
  go(0, n, 0);
  return hit / all;
}
const lf = [0];
for (let i = 1; i < 200; i++) lf[i] = lf[i - 1] + Math.log(i);
const choose = (n, k) => lf[n] - lf[k] - lf[n - k];
/** Fisher's exact test, two-sided, of k1 of n1 against k2 of n2. */
function fisher(k1, n1, k2, n2) {
  const K = k1 + k2;
  const p = (k) => Math.exp(choose(n1, k) + choose(n2, K - k) - choose(n1 + n2, K));
  const p0 = p(k1) * (1 + 1e-7);
  let s = 0;
  for (let k = Math.max(0, K - n2); k <= Math.min(K, n1); k++) if (p(k) <= p0) s += p(k);
  return Math.min(1, s);
}

// ── groups ──
const key = (r) => `${r.site}|${r.start}|${r.wind}|${r.embers ? 'on' : 'off'}`;
const groups = new Map();
for (const r of runs) {
  if (!groups.has(key(r))) groups.set(key(r), { site: r.site, start: r.start, wind: r.wind, embers: r.embers, A: [], B: [], C: [] });
  groups.get(key(r))[r.treatment].push(r);
}
const RULE = { arrivalMin: 15, areaHa: 20, areaPct: 25, crossPts: 50 };
const at300 = (r) => (r.pointS[1] ?? T) / 60;
const end = (r) => r.areaHa.at(-1);
const summary = (rs) => ({
  n: rs.length,
  areaHa: mean(rs.map(end)), areaSd: sd(rs.map(end)), area60Ha: mean(rs.map((r) => r.areaHa[5])), areaAllHa: mean(rs.map((r) => r.areaAllHa.at(-1))),
  arrivalMin: [0, 1, 2].map((q) => mean(rs.map((r) => (r.pointS[q] ?? T) / 60))), arrivalSd: sd(rs.map(at300)), reached: [0, 1, 2].map((q) => rs.filter((r) => r.pointS[q] !== null).length),
  arrivals300: rs.map((r) => (r.pointS[1] === null ? null : Math.round(r.pointS[1] / 6) / 10)),
  crossed: rs.filter((r) => r.crossS !== null).length, crossMin: rs.some((r) => r.crossS !== null) ? mean(rs.filter((r) => r.crossS !== null).map((r) => r.crossS / 60)) : null,
  edgeMin: rs.some((r) => r.edgeS !== null) ? Math.min(...rs.filter((r) => r.edgeS !== null).map((r) => r.edgeS / 60)) : null, touchedEdge: rs.filter((r) => r.edgeS !== null).length, spots: mean(rs.map((r) => r.spotFires)),
});
function compare(a, b) {
  const test = (f) => {
    const x = a.map(f);
    const y = b.map(f);
    const d = mean(y) - mean(x);
    const s = pooled(x, y);
    const p = permutation(x, y);
    return { diff: d, sd: s, p, overSeeds: Math.abs(d) > s && p < 0.01 };
  };
  const arrival = test(at300);
  const area = test(end);
  area.pct = (100 * area.diff) / mean(a.map(end));
  const ca = a.filter((r) => r.crossS !== null).length;
  const cb = b.filter((r) => r.crossS !== null).length;
  const crossing = { diffPts: 100 * (cb / b.length - ca / a.length), p: fisher(ca, a.length, cb, b.length) };
  crossing.overSeeds = crossing.p < 0.01;
  const matters = (f) => ({
    arrival: arrival.overSeeds && Math.abs(arrival.diff) >= f * RULE.arrivalMin,
    area: area.overSeeds && Math.abs(area.diff) >= f * RULE.areaHa && Math.abs(area.pct) >= f * RULE.areaPct,
    crossing: crossing.overSeeds && Math.abs(crossing.diffPts) >= Math.min(100, f * RULE.crossPts),
  });
  const any = (m) => m.arrival || m.area || m.crossing;
  return { arrival, area, crossing, matters: matters(1), any: any(matters(1)), anyHalf: any(matters(0.5)), anyDouble: any(matters(2)) };
}
const rows = [...groups.values()].filter((g) => ['A', 'B', 'C'].every((q) => g[q].length > 0)).map((g) => ({
  site: g.site, start: g.start, wind: g.wind, embers: g.embers, enough: ['A', 'B', 'C'].every((q) => g[q].length >= 8),
  A: summary(g.A), B: summary(g.B), C: summary(g.C), AB: compare(g.A, g.B), AC: compare(g.A, g.C), BC: compare(g.B, g.C),
}));
const order = ['katoomba', 'kanangra', 'grose'];
rows.sort((a, b) => Number(b.embers) - Number(a.embers) || order.indexOf(a.site) - order.indexOf(b.site) || a.start - b.start || (a.wind === b.wind ? 0 : a.wind === 'up' ? -1 : 1));
const verdict = {};
for (const embers of [true, false])
  for (const c of ['AB', 'AC', 'BC'])
    for (const size of ['any', 'anyHalf', 'anyDouble']) {
      const set = rows.filter((r) => r.embers === embers && r.enough);
      const hit = set.filter((r) => r[c][size]);
      const sites = new Set(hit.map((r) => r.site)).size;
      (verdict[embers ? 'embersOn' : 'embersOff'] ??= {})[`${c}.${size}`] = { groups: hit.length, of: set.length, sites, matters: hit.length >= 3 && sites >= 2 };
    }
writeFileSync(`${out}/groups.json`, `${JSON.stringify({ runs: runs.length, hours: T / 3600, tier: runs[0].tier, rule: RULE, verdict, rows }, (_, v) => (typeof v === 'number' ? Math.round(v * 1e5) / 1e5 : v), 1)}\n`);
writeFileSync(`${out}/runs.csv`, `id,site,start,wind,wind_from_deg,embers,treatment,seed,area_60min_ha,area_end_ha,area_end_all_cells_ha,arrival_60m_s,arrival_300m_s,arrival_600m_s,above_cliff_s,first_edge_s,burnt_cells_on_todays_walls,spot_fires\n${runs.map((r) => [r.id, r.site, r.start, r.wind, r.windFrom, r.embers ? 'on' : 'off', r.treatment, r.seed, r.areaHa[5], end(r), r.areaAllHa.at(-1), ...r.pointS.map((v) => v ?? ''), r.crossS ?? '', r.edgeS ?? '', r.burntOnTodaysWalls, r.spotFires].join(',')).join('\n')}\n`);

// ── tables ──
const NAME = { katoomba: 'Katoomba', kanangra: 'Kanangra', grose: 'Grose' };
const f0 = (v) => Math.round(v).toLocaleString('en');
const arr = (s) => (s.reached[1] === 0 ? 'never' : `${s.reached[1] < s.n ? '≥ ' : ''}${f0(s.arrivalMin[1])}${s.reached[1] < s.n ? ` (${s.reached[1]}/${s.n})` : ''}`);
const mark = (c) => (c.any ? `**yes** (${Object.entries(c.matters).filter(([, v]) => v).map(([k]) => k).join(', ')})` : 'no');
const table = (embers) =>
  ['| Site, start, wind | Area at 2 h, ha: A | B | C | Arrival at 300 m, min: A | B | C | Above the cliff: A | B | C | A to B matters | A to C matters |', '|---|---|---|---|---|---|---|---|---|---|---|---|']
    .concat(rows.filter((r) => r.embers === embers).map((r) => {
      const cells = [`${NAME[r.site]} ${r.start}, ${r.wind}`];
      for (const q of ['A', 'B', 'C']) cells.push(`${f0(r[q].areaHa)} ± ${f0(r[q].areaSd)}`);
      for (const q of ['A', 'B', 'C']) cells.push(arr(r[q]));
      for (const q of ['A', 'B', 'C']) cells.push(`${r[q].crossed}/${r[q].n}`);
      cells.push(mark(r.AB), mark(r.AC));
      return `| ${cells.join(' | ')} |`;
    })).join('\n');
const early = ['| Site, start, wind | Area at 1 h, ha: A | B | C | Above the cliff after, min: A | B | C | Edge of the area touched after, min (first run): A | B | C |', '|---|---|---|---|---|---|---|---|---|---|']
  .concat(rows.filter((r) => r.embers).map((r) => `| ${NAME[r.site]} ${r.start}, ${r.wind} | ${['A', 'B', 'C'].map((q) => f0(r[q].area60Ha)).join(' | ')} | ${['A', 'B', 'C'].map((q) => (r[q].crossMin === null ? 'never' : `${f0(r[q].crossMin)}${r[q].crossed < r[q].n ? ` (${r[q].crossed}/${r[q].n})` : ''}`)).join(' | ')} | ${['A', 'B', 'C'].map((q) => (r[q].edgeMin === null ? 'not' : f0(r[q].edgeMin))).join(' | ')} |`)).join('\n');
writeFileSync(`${out}/tables.md`, `# Tables made by scripts/analyze.mjs\n\nMean ± standard deviation between seeds. "≥" and (k/n): only k of n runs got there, the others count as the end of the run.\n\n## Embers on\n\n${table(true)}\n\n## Embers off\n\n${table(false)}\n\n## Embers on: after 1 hour, when the fire gets above, and the edge\n\nThe time above the cliff is the mean of the runs that got there.\n\n${early}\n\n## The rule\n\n\`\`\`json\n${JSON.stringify(verdict, null, 1)}\n\`\`\`\n`);

// ── figures ──
const COL = { A: '#257de0', B: '#f47230', C: '#00b894' };
const LAB = { A: 'A: as today', B: 'B: no cliffs', C: 'C: only bare rock' };
const INK = '#191919';
const INK2 = '#666666';
const GRID = '#e7e7e7';
const on = rows.filter((r) => r.embers);
const legend = (x, y) => ['A', 'B', 'C'].map((q, i) => `<circle cx="${x + i * 135}" cy="${y - 4}" r="5" fill="${COL[q]}"/><text x="${x + 10 + i * 135}" y="${y}" font-size="13">${LAB[q]}</text>`).join('');
{
  // Figure 1: when the fire reaches the point 300 m past the top, one row per group, embers on; every seed is a dot.
  const W = 860;
  const x0 = 210;
  const x1 = 720;
  const X = (m) => x0 + ((x1 - x0) * m) / (T / 60);
  const rowH = 42;
  const y0 = 104;
  let s = '';
  for (let m = 0; m <= T / 60; m += 20) s += `<line x1="${X(m)}" y1="${y0 - 10}" x2="${X(m)}" y2="${y0 + on.length * rowH}" stroke="${GRID}"/><text x="${X(m)}" y="${y0 + on.length * rowH + 18}" text-anchor="middle" font-size="12" fill="${INK2}">${m}</text>`;
  s += `<text x="${(x0 + x1) / 2}" y="${y0 + on.length * rowH + 38}" text-anchor="middle" font-size="12" fill="${INK2}">minutes after the fire starts</text><text x="${x1 + 70}" y="${y0 - 16}" text-anchor="middle" font-size="12" fill="${INK2}">not within ${T / 3600} h</text>`;
  on.forEach((r, i) => {
    const y = y0 + i * rowH;
    if (i % 4 === 0 && i > 0) s += `<line x1="10" y1="${y}" x2="${W - 10}" y2="${y}" stroke="#bdbdbd"/>`;
    s += `<text x="14" y="${y + 25}" font-size="13">${NAME[r.site]} ${r.start}, wind ${r.wind}</text>`;
    ['A', 'B', 'C'].forEach((q, j) => {
      const yy = y + 9 + j * 12;
      for (const v of r[q].arrivals300) if (v !== null) s += `<circle cx="${X(v).toFixed(1)}" cy="${yy}" r="4.5" fill="${COL[q]}" fill-opacity=".75" stroke="#fff" stroke-width="1"/>`;
      const missed = r[q].arrivals300.filter((v) => v === null).length;
      if (missed) s += `<circle cx="${x1 + 48}" cy="${yy}" r="4.5" fill="none" stroke="${COL[q]}" stroke-width="2"/><text x="${x1 + 58}" y="${yy + 4}" font-size="12">${missed} of ${r[q].n}</text>`;
    });
  });
  const H = y0 + on.length * rowH + 52;
  writeFileSync(`${out}/fig-arrival.svg`, `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${W} ${H}" font-family="system-ui, sans-serif" fill="${INK}"><rect width="${W}" height="${H}" fill="#fff"/>
<text x="14" y="26" font-size="17" font-weight="600">When the fire reaches the ground above the cliff</text><text x="14" y="46" font-size="13" fill="${INK2}">Point 300 m past the top of the cliff; embers on; each dot is one run (one seed).</text>${legend(20, 72)}${s}</svg>\n`);
}
{
  // Figure 2: burnt area over time, mean and range of the seeds, one small chart per group, embers on.
  const cw = 205;
  const ch = 150;
  const maxA = Math.ceil(Math.max(...runs.filter((r) => r.embers).map(end)) / 200) * 200;
  const steps = T / 600;
  let s = '';
  on.forEach((r, i) => {
    const px = 52 + (i % 4) * (cw + 8);
    const py = 118 + Math.floor(i / 4) * (ch + 48);
    const X = (q) => px + (cw - 24) * (q / steps);
    const Y = (a) => py + ch - (ch * a) / maxA;
    for (let a = 0; a <= maxA; a += maxA / 4) s += `<line x1="${px}" y1="${Y(a)}" x2="${px + cw - 24}" y2="${Y(a)}" stroke="${GRID}"/>${i % 4 === 0 ? `<text x="${px - 6}" y="${Y(a) + 4}" text-anchor="end" font-size="11" fill="${INK2}">${f0(a)}</text>` : ''}`;
    s += `<text x="${px}" y="${py - 9}" font-size="13" font-weight="600">${NAME[r.site]} ${r.start}, wind ${r.wind}</text>`;
    for (let h = 0; h <= T / 3600; h++) s += `<text x="${X(h * 6)}" y="${py + ch + 15}" text-anchor="middle" font-size="11" fill="${INK2}">${h} h</text>`;
    const g = groups.get(`${r.site}|${r.start}|${r.wind}|on`);
    for (const q of ['A', 'B', 'C']) {
      const col = Array.from({ length: steps }, (_, k) => g[q].map((v) => v.areaHa[k]));
      const hi = col.map((v, k) => `${X(k + 1).toFixed(1)},${Y(Math.max(...v)).toFixed(1)}`);
      const lo = col.map((v, k) => `${X(k + 1).toFixed(1)},${Y(Math.min(...v)).toFixed(1)}`).reverse();
      s += `<polygon points="${X(0)},${Y(0)} ${hi.join(' ')} ${lo.join(' ')}" fill="${COL[q]}" fill-opacity=".18"/><polyline points="${X(0)},${Y(0)} ${col.map((v, k) => `${X(k + 1).toFixed(1)},${Y(mean(v)).toFixed(1)}`).join(' ')}" fill="none" stroke="${COL[q]}" stroke-width="2"/>`;
    }
  });
  const H = 118 + Math.ceil(on.length / 4) * (ch + 48);
  writeFileSync(`${out}/fig-area.svg`, `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 910 ${H}" font-family="system-ui, sans-serif" fill="${INK}"><rect width="910" height="${H}" fill="#fff"/>
<text x="14" y="26" font-size="17" font-weight="600">Burnt area over time, in hectares</text><text x="14" y="46" font-size="13" fill="${INK2}">Embers on. Line: mean of the seeds; band: smallest to largest. Only ground that can burn in all three treatments.</text>${legend(20, 74)}${s}</svg>\n`);
}
console.log(`${runs.length} runs, ${rows.length} groups`);
console.log(JSON.stringify(verdict));
