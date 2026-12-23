#!/usr/bin/env node
/**
 * Makes the validity card's data (src/sim/validation/card.json) and the claims page (docs/validity/claims.md) from the claims register
 * (claims.json) and what was measured, so that no figure of either is typed by hand (plan 15d ideas 2 and 23).
 *
 *   node scripts/validity-card.mjs                         remake card.json and claims.md from the files as they are
 *   node scripts/validity-card.mjs --merge RUN.jsonl REPORT.json RELEASE
 *       first write src/sim/validation/results/validity-run.json from a full run:
 *         FIRESIM_VALIDITY_OUT=RUN.jsonl SLOW=1 npx vitest run <the validity test files> --reporter=json --outputFile=REPORT.json
 *       (RUN.jsonl is what the checks measured, REPORT.json is vitest's own pass or fail per test,
 *       RELEASE the release it is for, for example 0.10.0), then remake both.
 *
 *   node scripts/validity-card.mjs --sweep RUN.jsonl YYYY-MM-DD
 *       first write src/sim/validation/results/fuzz-sweep.json from the lines of one or more sweeps (FIRESIM_VALIDITY_OUT, see fuzz.test.ts), then remake both.
 *
 * Before the run of a release is recorded, results/validity-run.json and results/cross-engine.json do not exist: the card and the page then say so.
 *
 * Inputs: claims.json, golden/*.json, results/validity-run.json, results/cross-engine.json (written by e2e/validity-engines.spec.ts),
 * studies/simulation-validity/tiers/summary.json and studies/desktop-simulation/01-cost-vs-detail/data/convergence-diff.json.
 * claims.test.ts fails when either output is out of date with them. Loads the TypeScript kit through the repository's own Vite.
 */
import { createServer } from 'vite';
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { dirname, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const args = process.argv.slice(2);

if (args[0] === '--merge') {
  const [, jsonl, report, release] = args;
  if (!jsonl || !report || !/^\d+\.\d+\.\d+$/.test(release ?? '')) throw new Error('usage: validity-card.mjs --merge RUN.jsonl REPORT.json RELEASE');
  const measures = {};
  for (const line of readFileSync(jsonl, 'utf8').split('\n').filter(Boolean)) {
    const { id, ...rest } = JSON.parse(line);
    if (measures[id] === undefined) measures[id] = rest;
    else if (Array.isArray(measures[id])) measures[id].push(rest);
    else measures[id] = [measures[id], rest];
  }
  const rep = JSON.parse(readFileSync(report, 'utf8'));
  const tests = [];
  for (const f of rep.testResults) {
    const file = relative(root, f.name).split('\\').join('/');
    // The file also names the engine of the run (process.version): merge on the machine and in the folder that ran the tests.
    if (!file.startsWith('src/')) throw new Error(`${f.name} is not in this folder: run --merge where the tests ran`);
    for (const a of f.assertionResults) tests.push({ file, title: a.title, fullName: a.fullName, status: a.status === 'passed' ? 'passed' : a.status === 'failed' ? 'failed' : 'skipped' });
  }
  const out = {
    release,
    ranAt: new Date(rep.startTime).toISOString(),
    node: process.version,
    platform: `${process.platform} ${process.arch}`,
    command: 'FIRESIM_VALIDITY_OUT=run.jsonl SLOW=1 npx vitest run src/sim/validation/properties.test.ts src/sim/validation/convergence.test.ts src/sim/validation/fuzz.test.ts src/sim/validation/golden/golden.test.ts --reporter=json',
    tests,
    measures,
  };
  mkdirSync(resolve(root, 'src/sim/validation/results'), { recursive: true });
  writeFileSync(resolve(root, 'src/sim/validation/results/validity-run.json'), `${JSON.stringify(out, null, 2)}\n`);
  console.log(`wrote src/sim/validation/results/validity-run.json: ${tests.length} tests, ${Object.keys(measures).length} measures`);
}

if (args[0] === '--sweep') {
  const [, jsonl, day] = args;
  if (!jsonl || !/^\d{4}-\d\d-\d\d$/.test(day ?? '')) throw new Error('usage: validity-card.mjs --sweep RUN.jsonl YYYY-MM-DD');
  const lines = readFileSync(jsonl, 'utf8').split('\n').filter(Boolean).map((l) => JSON.parse(l));
  const part = (id) => {
    const parts = lines.filter((l) => l.id === id).sort((a, b) => a.from - b.from);
    if (!parts.length) throw new Error(`no ${id} in ${jsonl}`);
    parts.forEach((p, i) => {
      if (i && p.from !== parts[i - 1].from + parts[i - 1].cases) throw new Error(`${id}: the seeds from ${p.from} do not follow the part before`);
    });
    const sum = (f) => parts.reduce((a, p) => a + f(p), 0);
    const f3Seeds = parts.flatMap((p) => p.knownFindingF3Seeds);
    return { from: parts[0].from, cases: sum((p) => p.cases), snapshots: sum((p) => p.snapshots), casesWithProblems: sum((p) => p.failingSeeds.length), f3Count: f3Seeds.length, f3Seeds };
  };
  const out = {
    about: 'The long fuzz sweep (src/sim/validation/fuzz.test.ts; contract 0.10.0, 4.3 item 3), beyond the seeds of the SLOW run. Written by scripts/validity-card.mjs --sweep from what the checks recorded. The standard-tier seeds 2001 to 2004 are also in the SLOW run and are counted once. casesWithProblems counts the cases that broke an invariant; f3 is the known finding F3 (a head rate still shown when the fire has stopped).',
    command: 'FIRESIM_VALIDITY_OUT=sweep.jsonl SLOW=1 FUZZ_FROM=... FUZZ_N=... FUZZ_STD_FROM=... FUZZ_STD_N=... npx vitest run src/sim/validation/fuzz.test.ts (in parts)',
    ranAt: day,
    node: process.version,
    fast: part('F-fuzz-fast'),
    standard: part('F-fuzz-standard'),
  };
  writeFileSync(resolve(root, 'src/sim/validation/results/fuzz-sweep.json'), `${JSON.stringify(out, null, 2)}\n`);
  console.log(`wrote src/sim/validation/results/fuzz-sweep.json: ${out.fast.cases} fast and ${out.standard.cases} standard cases, ${out.fast.casesWithProblems + out.standard.casesWithProblems} with problems`);
}

const server = await createServer({
  root,
  configFile: false,
  logLevel: 'error',
  appType: 'custom',
  server: { middlewareMode: true, hmr: false, watch: null },
  optimizeDeps: { noDiscovery: true, include: [] },
});
try {
  const kit = await server.ssrLoadModule('/src/sim/validation/claimsKit.ts');
  const claims = kit.loadClaims();
  const src = kit.loadSources();
  const ids = kit.goldenFiles();
  const golden = ids.map((id) => JSON.parse(readFileSync(resolve(root, `src/sim/validation/golden/${id}.json`), 'utf8')));
  // Both are made before either is written: a run that lacks a figure stops here and leaves the two files as they were.
  const card = kit.buildCard(claims, src, ids, golden);
  const page = kit.claimsMarkdown(claims, src);
  writeFileSync(resolve(root, 'src/sim/validation/card.json'), `${JSON.stringify(card, null, 2)}\n`);
  mkdirSync(resolve(root, 'docs/validity'), { recursive: true });
  writeFileSync(resolve(root, 'docs/validity/claims.md'), page);
  const run = card.run ? `${card.properties.hold} of ${card.properties.total} properties hold, ${card.properties.findings} known finding(s); ${card.goldens.hold} of ${card.goldens.total} goldens` : 'the run of this release is not recorded yet';
  console.log(`wrote src/sim/validation/card.json (${run}) and docs/validity/claims.md (${claims.claims.length} claims)`);
} finally {
  await server.close();
}
process.exit(0);
