#!/usr/bin/env node
/**
 * Writes last-run.json from one or more runs of the validity checks on the same commit: which test gave what, and what was measured.
 * The card "How sure are we?" takes its figures from it (Fs.App.Tests/ValidityFiguresTests works them out again).
 *   node record.mjs YYYY-MM-DD COMMIT RUN...    each RUN is a path without its ending: RUN.trx (the report) and RUN.jsonl (FS_VALIDITY_OUT)
 */
import { readFileSync, writeFileSync } from 'node:fs';

const [ranAt, commit, ...runs] = process.argv.slice(2);
if (!/^\d{4}-\d\d-\d\d$/.test(ranAt ?? '') || !/^[0-9a-f]{8,40}$/.test(commit ?? '') || !runs.length) throw new Error('usage: record.mjs YYYY-MM-DD COMMIT RUN...');
const text = (s) => s.replace(/&quot;/g, '"').replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&amp;/g, '&');
const tests = {};
const measures = {};
for (const run of runs) {
  const trx = readFileSync(`${run}.trx`, 'utf8');
  const classOf = new Map([...trx.matchAll(/<UnitTest [^>]*?id="([^"]+)"[\s\S]*?className="([^"]+)"/g)].map((m) => [m[1], m[2].split('.').pop()]));
  for (const [tag] of trx.matchAll(/<UnitTestResult [^>]*>/g)) {
    const of = (name) => tag.match(new RegExp(` ${name}="([^"]*)"`))[1];
    const outcome = of('outcome');
    if (outcome !== 'NotExecuted') tests[`${classOf.get(of('testId'))}.${text(of('testName'))}`] = outcome;
  }
  for (const line of readFileSync(`${run}.jsonl`, 'utf8').split('\n').filter(Boolean)) {
    const at = line.indexOf(' {') < 0 ? line.indexOf(' [') : line.indexOf(' {');
    measures[line.slice(0, at)] = JSON.parse(line.slice(at + 1));
  }
}
const sorted = (o) => Object.fromEntries(Object.entries(o).sort(([a], [b]) => (a < b ? -1 : 1)));
const lines = (o) => Object.entries(sorted(o)).map(([k, v]) => `    ${JSON.stringify(k)}: ${JSON.stringify(v)}`).join(',\n');
writeFileSync(new URL('last-run.json', import.meta.url), `{\n  "ranAt": "${ranAt}",\n  "commit": "${commit}",\n  "tests": {\n${lines(tests)}\n  },\n  "measures": {\n${lines(measures)}\n  }\n}\n`);
const count = (o) => Object.values(tests).filter((x) => x === o).length;
console.log(`last-run.json: ${count('Passed')} passed, ${Object.keys(tests).length - count('Passed')} not, ${Object.keys(measures).length} measures`);
