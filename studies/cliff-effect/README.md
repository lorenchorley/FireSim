# Cliff effect: does the way cliffs are treated change the results?

**Question.** In FireSim a cliff is a wall that fire cannot burn. The owner doubted that this is realistic. If cliffs were treated in another way, would the results
change enough to matter? (contract 0.10.0, section 4.6 b; decision D42)

**Status.** Done on 2026-12-23, 576 runs. The answer is at the top of [RESULTS.md](RESULTS.md).

**What it does not answer.** Which treatment is right. That needs somebody who knows how fire behaves on these cliffs.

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

## Run it again

From the root of the repository, with the packages installed (made with Node 24; no other package is needed):

```
S=studies/cliff-effect/scripts
node $S/launch.mjs map.ts studies/cliff-effect/results
node $S/make-jobs.mjs /tmp/jobs.json standard 2 katoomba,kanangra,grose 1,2 1 8 8
bash $S/batch.sh /tmp/jobs.json /tmp/runs 6
node $S/analyze.mjs /tmp/runs studies/cliff-effect/results
```

**Source and licence.** No new input. The terrain, vegetation and canopy are the files bundled in `public/demo/` (their sources and licences are in
`public/demo/provenance.json`). What is committed here is output of the simulation and of these scripts.
