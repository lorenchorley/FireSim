// Writes the job list. Seeds come first in the order, so a set that is cut short is still balanced.
//   node studies/cliff-effect/scripts/make-jobs.mjs <out.json> <tier> <hours> <sites> <starts> <first seed> <seeds with embers> <seeds without> [treatments, default A,B,C]
import { writeFileSync } from 'node:fs';
const [out, tier, hours, sites, starts, first, on, off, treatments = 'A,B,C'] = process.argv.slice(2);
const jobs = [];
for (let q = 0; q < Math.max(+on, +off); q++)
  for (const site of sites.split(','))
    for (const start of starts.split(',').map(Number))
      for (const wind of ['up', 'across'])
        for (const embers of [true, false]) {
          if (q >= (embers ? +on : +off)) continue;
          for (const treatment of treatments.split(',')) {
            const seed = +first + q;
            jobs.push({ id: `${tier}-${site}-${start}-${wind}-${embers ? 'on' : 'off'}-${treatment}-s${seed}`, site, start, wind, embers, treatment, seed, tier, hours: +hours });
          }
        }
writeFileSync(out, `${JSON.stringify(jobs, null, 1)}\n`);
console.log(`${jobs.length} runs`);
