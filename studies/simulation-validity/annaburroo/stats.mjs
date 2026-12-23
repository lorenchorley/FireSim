// The measures of METHOD.md section 8, shared by the two levels.
import { readFileSync } from 'node:fs';

/** Rows of fires.csv (numbers as numbers). */
export function readFires(url = new URL('./fires.csv', import.meta.url)) {
  const [head, ...rows] = readFileSync(url, 'utf8').trim().split(/\r?\n/).filter((l) => !l.startsWith('#')).map((l) => l.split(','));
  const text = new Set(['fire', 'treatment', 'state', 'note']);
  return rows.map((r) => Object.fromEntries(head.map((h, i) => [h, text.has(h) ? r[i] : Number(r[i])])));
}

export const MARKS = { mape: 30, bias: 20, within35: 68 };

/** Pairs [predicted, measured] in the same unit. MAE in that unit, the others in %. */
export function measures(pairs) {
  if (!pairs.length || pairs.some(([p, o]) => !Number.isFinite(p) || !(o > 0))) throw new Error('measures: a value is missing');
  const n = pairs.length;
  const sum = (f) => pairs.reduce((a, [p, o]) => a + f(p, o), 0);
  const m = {
    n,
    mae: sum((p, o) => Math.abs(p - o)) / n,
    mape: (100 * sum((p, o) => Math.abs(p - o) / o)) / n,
    bias: (100 * sum((p, o) => p - o)) / sum((_, o) => o),
    within35: (100 * sum((p, o) => (Math.abs(p - o) <= 0.35 * o ? 1 : 0))) / n,
  };
  m.pass = m.mape <= MARKS.mape && Math.abs(m.bias) <= MARKS.bias && m.within35 >= MARKS.within35;
  return m;
}

const f1 = (x) => (Math.round(x * 10) / 10).toFixed(1);
export const tableHead = '| Comparison | Fires | Typical error (MAPE, %) | Bias (%) | Within 35 % (% of fires) | Mean absolute error (m/s) | Meets the three marks? |\n|---|---|---|---|---|---|---|';
export const tableRow = (name, m) => `| ${name} | ${m.n} | ${f1(m.mape)} | ${m.bias > 0 ? '+' : ''}${f1(m.bias)} | ${f1(m.within35)} | ${m.mae.toFixed(2)} | ${m.pass ? 'yes' : 'no'} |`;
