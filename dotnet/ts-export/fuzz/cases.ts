/** The body of run.mjs: one file for each seed. */
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { gzipSync } from 'node:zlib';
import { encodeMessage } from '../../../src/sim/remote/codec';
import { drawFuzz } from '../../../src/sim/validation/fuzzCases';

const [out, from, count, tier] = process.argv.slice(2);
mkdirSync(out!, { recursive: true });
for (let seed = Number(from); seed < Number(from) + Number(count); seed++) {
  const c = drawFuzz(seed, tier === 'standard' ? 'standard' : 'fast');
  writeFileSync(join(out!, `${seed}.bin.gz`), gzipSync(encodeMessage({ type: 'init', scenario: c.scenario } as never)));
  writeFileSync(join(out!, `${seed}.json`), JSON.stringify({ tier: c.tier, cellM: c.cellM, durationS: c.durationS, moisturePct: c.moistureHookPct, embers: c.embers, ignitions: c.ignitions.map((i) => i.time), label: c.label }));
}
console.log(`${count} cases from seed ${from} in ${out}`);
