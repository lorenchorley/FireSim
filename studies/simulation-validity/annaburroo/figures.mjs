// Draws figure-1-formula.svg and figure-2-whole-runs.svg from level1.csv and level2.csv.
//   node studies/simulation-validity/annaburroo/figures.mjs
import { readFileSync, writeFileSync } from 'node:fs';

const csv = (name) => {
  const [head, ...rows] = readFileSync(new URL(name, import.meta.url), 'utf8').trim().split('\n').map((l) => l.split(','));
  return rows.map((r) => Object.fromEntries(head.map((h, i) => [h, r[i]])));
};
const S = { w: 640, h: 600, l: 64, t: 92, side: 440 };
const INK = '#191919', SOFT = '#666666', GRID = '#e6e6e6';

/** A square scatter plot of FireSim's speed (up) against the measured speed (across), with the ±35 % band. */
function scatter({ file, title, sub, xName, yName, max, series }) {
  const x = (v) => S.l + (v / max) * S.side;
  const y = (v) => S.t + S.side - (v / max) * S.side;
  const text = (px, py, s, o = '') => `<text x="${px.toFixed(1)}" y="${py.toFixed(1)}" ${o}>${s}</text>`;
  const p = [];
  p.push(`<rect width="${S.w}" height="${S.h}" fill="#ffffff"/>`);
  p.push(text(S.l, 26, title, `font-size="17" font-weight="600" fill="${INK}"`), text(S.l, 47, sub, `font-size="13" fill="${SOFT}"`));
  const top = max / 1.35;
  p.push(`<path d="M${x(0)} ${y(0)} L${x(top).toFixed(1)} ${y(max)} L${x(max)} ${y(max)} L${x(max)} ${y(0.65 * max).toFixed(1)} Z" fill="#f2f2f2"/>`);
  for (let v = 0; v <= max + 1e-9; v += 0.5) {
    p.push(`<path d="M${x(v)} ${y(0)} V${y(max)} M${x(0)} ${y(v)} H${x(max)}" stroke="${GRID}"/>`);
    p.push(text(x(v), y(0) + 19, v.toFixed(1), `text-anchor="middle" font-size="12" fill="${SOFT}"`), text(x(0) - 9, y(v) + 4, v.toFixed(1), `text-anchor="end" font-size="12" fill="${SOFT}"`));
  }
  p.push(`<path d="M${x(0)} ${y(0)} L${x(max)} ${y(max)}" stroke="${SOFT}" stroke-width="1.5" stroke-dasharray="5 4"/>`);
  p.push(text(x(max) + 8, y(max) + 5, 'equal speeds', `font-size="12" fill="${SOFT}"`), text(x(max) + 8, y(0.82 * max) + 4, 'grey: within 35 %', `font-size="12" fill="${SOFT}"`));
  p.push(text(x(max / 2), y(0) + 44, xName, `text-anchor="middle" font-size="13" fill="${INK}"`), text(0, 0, yName, `text-anchor="middle" font-size="13" fill="${INK}" transform="translate(20 ${y(max / 2)}) rotate(-90)"`));
  let lx = S.l;
  for (const s of series) {
    for (const [a, b] of s.points) {
      if (a > max || b > max) throw new Error(`${file}: a point is outside the axes (${a}, ${b})`);
      p.push(`<circle cx="${x(a).toFixed(1)}" cy="${y(b).toFixed(1)}" r="4" fill="${s.color}" stroke="#ffffff" stroke-width="1"/>`);
    }
    p.push(`<circle cx="${lx + 5}" cy="69" r="5" fill="${s.color}"/>`, text(lx + 15, 73, s.name, `font-size="13" fill="${INK}"`));
    lx += 40 + 7 * s.name.length;
  }
  writeFileSync(new URL(file, import.meta.url), `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${S.w} ${S.h}" width="${S.w}" height="${S.h}" font-family="system-ui, sans-serif" role="img" aria-label="${title}. ${sub}">\n${p.join('\n')}\n</svg>\n`);
}

const one = csv('level1.csv');
const pick = (rows, a, b) => rows.map((r) => [Number(r[a]), Number(r[b])]);
scatter({
  file: 'figure-1-formula.svg', title: 'The grass formula alone', sub: '120 fires, measured wind, moisture and curing', max: 3,
  xName: 'Observed speed (m/s)', yName: 'Speed given by the formula (m/s)',
  series: [
    { name: 'grass not cut', color: '#257de0', points: pick(one.filter((r) => r.state === 'natural'), 'ros_ms', 'formula_ms') },
    { name: 'cut grass', color: '#f47230', points: pick(one.filter((r) => r.state === 'grazed'), 'ros_ms', 'formula_ms') },
  ],
});
const two = csv('level2.csv');
scatter({
  file: 'figure-2-whole-runs.svg', title: 'Whole runs on a flat plot, 10 m cells', sub: 'The same 120 fires; mean speed from the lighting to the last mapped edge', max: 3,
  xName: 'Measured speed over the whole fire (m/s)', yName: 'Speed in the FireSim run (m/s)',
  series: [
    { name: 'FireSim as it is', color: '#257de0', points: pick(two, 'whole_fire_ms', 'main_ms') },
    { name: 'without its slow start', color: '#f47230', points: pick(two, 'whole_fire_ms', 'nobuild_ms') },
  ],
});
