// The measures of METHOD.md section 4 for every <kind>-<cell>-<rule>.csv in a folder.
//   node report.mjs <folder>
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { measures, tableHead, tableRow } from '../annaburroo/stats.mjs';

console.log(tableHead);
for (const f of readdirSync(process.argv[2]).filter((n) => /^(line|point)-\d+-\w+\.csv$/.test(n)).sort()) {
  const pairs = readFileSync(join(process.argv[2], f), 'utf8').trim().split('\n').slice(1).map((l) => l.split(',').slice(2).map(Number));
  const share = pairs.map(([p, o]) => p / o).sort((a, b) => a - b);
  console.log(tableRow(`${f.replace('.csv', '')} (middle share ${share[share.length >> 1].toFixed(2)})`, measures(pairs)));
}
