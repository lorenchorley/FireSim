// Prints what no recorded run of the TypeScript explain engine reached: node coverage-report.mjs <FS_COVER dir>.
// Line numbers are those of the transformed source; the text shown is enough to find the place.
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const dir = process.argv[2];
const all = new Map();
for (const f of readdirSync(dir)) {
  for (const s of JSON.parse(readFileSync(join(dir, f), 'utf8'))) {
    const run = new Uint8Array(s.source.length);
    // Outer ranges first: a nested range overrides the one around it.
    for (const r of s.ranges.sort((a, b) => a.startOffset - b.startOffset || b.endOffset - a.endOffset)) run.fill(r.count > 0 ? 1 : 0, r.startOffset, r.endOffset);
    const key = `${s.url.replace(/^.*src[\\/]explain[\\/]/, '')}#${s.source.length}`;
    const held = all.get(key);
    if (!held) all.set(key, { source: s.source, run });
    else for (let i = 0; i < run.length; i++) held.run[i] |= run[i];
  }
}
for (const [key, { source, run }] of [...all].sort()) {
  let missed = 0;
  const out = [];
  for (let i = 0; i < run.length; ) {
    if (run[i]) {
      i++;
      continue;
    }
    let j = i;
    while (j < run.length && !run[j]) j++;
    const text = source.slice(i, j).replace(/\s+/g, ' ').trim();
    if (/[A-Za-z0-9'"`]/.test(text)) {
      missed += j - i;
      out.push(`  ${source.slice(0, i).split('\n').length}: ${text.slice(0, 150)}`);
    }
    i = j;
  }
  console.log(`${key.split('#')[0]}: ${(100 - (100 * missed) / source.length).toFixed(1)} % run, ${out.length} places not run`);
  for (const line of out) console.log(line);
}
