# Cliff effect: does the way cliffs are treated change the results?

**Question.** In FireSim a cliff is a wall that fire cannot burn. The owner doubted that this is realistic. If cliffs were treated in another way, would the results
change enough to matter? (contract 0.10.0, section 4.6 b; decision D42)

**Status.** Done on 2026-12-23, 576 runs. The answer is at the top of [RESULTS.md](RESULTS.md).

**Second question: which treatment is right?** Looked into on 2026-12-24, from documents and from open maps of real fires. The answer is at the top of [EVIDENCE.md](EVIDENCE.md): steep slopes that trees cover should not be
walls; for bare rock and broken cliffs the evidence does not support a new rule. The proposed rule is written for the C# port in [SPEC-FOR-CSHARP.md](SPEC-FOR-CSHARP.md). `src/` is not changed.

## Files

| File | What |
|---|---|
| [METHOD.md](METHOD.md) | the three treatments, the runs, and the decision rule, committed before the runs |
| [RESULTS.md](RESULTS.md) | the answer, the tables, the figures, the limits |
| `scripts/launch.mjs` | loads the study and `src/` in Node, with the repository's own Vite |
| `scripts/kit.ts` | the site, the three treatments, the wind |
| `scripts/map.ts` | step 1: what each treatment changes, and where the fires start (no fire is run) |
| `scripts/make-jobs.mjs`, `run.ts`, `batch.sh` | step 2: the runs; a set that was cut goes on from what is done |
| `scripts/analyze.mjs` | step 3: the decision rule, the tables, the figures |
| `results/sites.json`, `results/map-*.svg` | counts, starts and fixed points; the maps |
| `results/runs.csv` | one line per run |
| `results/groups.json`, `results/tables.md` | the groups and the outcome of the rule |
| [EVIDENCE-METHOD.md](EVIDENCE-METHOD.md) | second question: the measurement and its decision rule, committed before the fire data was measured |
| [EVIDENCE.md](EVIDENCE.md) | second question: the answer, the sources, the measurement, the limits |
| [SPEC-FOR-CSHARP.md](SPEC-FOR-CSHARP.md) | the proposed rule for the C# port, with cases for a unit test |
| `scripts/evidence-fetch.mjs` | fetches the open data into a folder outside the repository |
| `scripts/evidence.ts`, `evidence-check.ts` | the measurement; the check made after the first results |
| `scripts/cliffRule.ts`, `evidence-rules.ts`, `evidence-runs.mjs` | the proposed rule; what it opens; its runs against today's rule |
| `results/evidence*.json`, `evidence-runs.csv`, `spec-cases.json` | the results of these scripts; `evidence-sources.json` lists every fetched file with its checksum |

## Run it again

From the root of the repository, with the packages installed (made with Node 24; no other package is needed):

```
S=studies/cliff-effect/scripts
node $S/launch.mjs map.ts studies/cliff-effect/results
node $S/make-jobs.mjs /tmp/jobs.json standard 2 katoomba,kanangra,grose 1,2 1 8 8
bash $S/batch.sh /tmp/jobs.json /tmp/runs 6
node $S/analyze.mjs /tmp/runs studies/cliff-effect/results
```

The second question (about 100 MB are fetched; the height service is slow, so allow an hour):

```
node $S/evidence-fetch.mjs /tmp/open
node $S/launch.mjs evidence.ts /tmp/open fire studies/cliff-effect/results/evidence.json
node $S/launch.mjs evidence-check.ts /tmp/open studies/cliff-effect/results/evidence-check.json
node $S/launch.mjs evidence-rules.ts studies/cliff-effect/results/evidence-rules.json
node $S/launch.mjs cliffRule.ts studies/cliff-effect/results/spec-cases.json
node $S/make-jobs.mjs /tmp/jobs2.json standard 2 katoomba,kanangra,grose 1,2 1 3 0 A,E
node $S/make-jobs.mjs /tmp/jobs3.json standard 2 katoomba,kanangra,grose 1,2 1 8 1 D
bash $S/batch.sh /tmp/jobs2.json /tmp/runs2 2 && bash $S/batch.sh /tmp/jobs3.json /tmp/runs2 2   # ours was cut after 136 runs
node $S/evidence-runs.mjs /tmp/runs2 studies/cliff-effect/results/evidence-runs.csv studies/cliff-effect/results/evidence-runs.json
```

**Source and licence, first question.** No new input. The terrain, vegetation and canopy are the files bundled in `public/demo/` (their sources and licences are in
`public/demo/provenance.json`). What is committed here is output of the simulation and of these scripts.
The data of the second question and its licences are listed at the end of [EVIDENCE.md](EVIDENCE.md).
