#!/usr/bin/env node
// node compare.mjs REFERENCE_DIR OTHER_DIR... : for each time, the area and the cells whose arrival time differs from the reference.
import { readFileSync } from 'node:fs';
import { join } from 'node:path';

const load = (dir) => JSON.parse(readFileSync(join(dir, 'figures.json'), 'utf8'));
const cells = (dir, t) => {
  const b = readFileSync(join(dir, `arrival-${t}.f32`));
  return new Float32Array(b.buffer, b.byteOffset, b.byteLength / 4);
};
const [ref, ...others] = process.argv.slice(2);
for (const other of others) {
  for (const [i, f] of load(other).entries()) {
    const r = load(ref)[i];
    const a = cells(ref, r.t), b = cells(other, f.t);
    let differ = 0, onlyOne = 0, most = 0;
    for (let k = 0; k < a.length; k++) {
      if (Object.is(a[k], b[k])) continue;
      differ++;
      if (Number.isFinite(a[k]) && Number.isFinite(b[k]) && a[k] >= 0 && b[k] >= 0) most = Math.max(most, Math.abs(a[k] - b[k]));
      else onlyOne++;
    }
    console.log(`${other} against ${ref} at ${f.t} s: area ${f.areaHa.toFixed(2)} / ${r.areaHa.toFixed(2)} ha, arrival ${differ} cells differ of ${a.length} (${onlyOne} burnt in one only, most ${most.toPrecision(3)} s apart), snapshot ${f.snapshotHash === r.snapshotHash ? 'same' : 'differs'}`);
  }
}
