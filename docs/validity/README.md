# Validity checks (release 0.10.0, plan 15d)

What the simulation is checked against, how to run the checks, and what they found. The question behind them: **how far can a number the app shows be trusted?**
The answer so far, in one sentence: it is held to its own formulas, to published rules of thumb, to properties that must hold and to a finer run of itself,
and **not to a recorded fire, another fire model or measured wind over hills**.

The register of every claim is [`claims.md`](claims.md) (made from `src/sim/validation/claims.json`). The desk research and ideas are in
[`studies/simulation-validity/`](../../studies/simulation-validity/README.md).

**State on 2026-12-23.** The checks are in the tree and pass. The recorded results of this release (the stored summaries of the fixed scenarios, `results/validity-run.json`,
`results/cross-engine.json`) are **not made yet**: the Head fire figure is being corrected, and the snapshot hash covers it. Until they are recorded the card and the register say so.
See "Recording the results of a release" below.

## What is checked, and where

| Check | Files | Asks | Run |
|---|---|---|---|
| V1 to V22 (before 0.10.0) | `src/sim/validation/*.test.ts`, `src/sim/validation.test.ts` | Does the code do what the specification and published rules of thumb say? | `npx vitest run src/sim/validation/` (SLOW=1 for the slow ones) |
| **Properties** | `src/sim/validation/properties.test.ts`, `randomCases.ts`, `propertyKit.ts` | Turn the map, add wind, add moisture, add a firebreak, make a change later: must the result move the way it should? Over seeded random terrains, no reference answer. | `SLOW=1 npx vitest run src/sim/validation/properties.test.ts` |
| **Convergence** | `src/sim/validation/convergence.test.ts` | Does a smaller step or finer cells give nearly the same fire, inside a band written first? Synthetic terrain, Katoomba, Warrumbungles. | `SLOW=1 npx vitest run src/sim/validation/convergence.test.ts` |
| **Stress and fuzz** | `src/sim/validation/fuzz.test.ts`, `fuzzCases.ts` | Random terrain, weather and ignitions, extremes included: any NaN, impossible area, runaway growth, or a burnt cell that un-burns? | `SLOW=1 npx vitest run src/sim/validation/fuzz.test.ts`; a long sweep: `FUZZ_FROM=3001 FUZZ_N=500 FUZZ_STD_N=20 SLOW=1 npx vitest run src/sim/validation/fuzz.test.ts` |
| **Golden scenarios** | `src/sim/validation/golden/` | Six fixed scenarios whose summaries and snapshot hash are stored, with the engine that recorded them: is a change in results noticed? | `npx vitest run src/sim/validation/golden/golden.test.ts`; rewrite with `npm run golden:update` (prints the diff; refuses to run when `CI` is set) |
| **Across engines** | `e2e/validity-engines.spec.ts`, `scripts/validity-engines-export.mjs` | Does the same scenario give the same snapshot in Node and in a Chromium Web Worker? | `npx playwright test e2e/validity-engines.spec.ts` (builds, serves, runs Chromium) |
| **Tiers** | `studies/simulation-validity/tiers/` | How far do Fast, Standard and High differ on real terrain with a fire? | see its README (20 rows, about half an hour) |
| **The register and the card** | `src/sim/validation/claims.json`, `claims.test.ts`, `claimsKit.ts`, `scripts/validity-card.mjs`, `src/ui/validityCard.ts` | Does every claim name a check that exists? Is the card made from the register and the run, with no figure typed by hand? | `node scripts/validity-card.mjs` remakes `card.json` and `claims.md` |

## The pass marks were written first

`src/sim/validation/passMarks.json` was committed **before** any property, golden, fuzz, tier or cross-engine code existed (its first commit contains nothing else). Each check
reads its number from it, so the mark tested is the mark written first (the revisions of 2026-12-23 were committed before any result was recorded on this tree). Where a mark could not be met, the file's `revisions` says what changed and why, and tells apart
a mark **set after measuring**, a **narrowing** and a **failed mark reported as a finding**. Nothing was widened to make a check pass.

## What the checks found (reported, not fixed: the solver was not touched)

- **Rotation is exact to rounding, not bit for bit.** A terrain, wind and ignition turned by 90, 180 or 270 degrees give the turned fire; the burnt cells at every 600 s mark were equal in
  all 24 turned runs but the arrival times differed by up to 0.0017 s (a few units of a 32-bit float; floating-point order). The pre-registered bit for bit mark was missed; the check asserts the
  measured 0.01 s.
- **F1: the Head fire figure can be above the model's speed limit.** `SimStats.headRos`, which the Head fire tile shows, reads the stored rate of an ignition cell, which is the model's own and
  not held to the 6 m/s (21.6 km/h) cap. A line ignition on steep ground shows far more for the first minutes (fuzz seed 1027: 28.2 m/s, about 101 km/h), and the value can stay after the front
  has died out (seed 1030). The front itself never outruns the cap. How often: in 3 of the first 40 fast-tier seeds (1027, 1030, 1037), and in the long sweep of November
  (`src/sim/validation/results/fuzz-sweep.json`, 500 fast-tier and 20 standard-tier cases) in 22 and 1. **It is being fixed for 0.10.0 on its own branch.** Until the fix is in this tree the
  sweep counts these cases and does not fail on them; after it, the line marked F1 in `fuzzCases.ts` becomes a failure like the others.
  To reproduce: `drawFuzz(1027)` in `src/sim/validation/fuzzCases.ts`, run it, read `stats.headRos` of the first snapshots.
- **F2: one solver step case is just outside its band.** On the synthetic terrain of seed 601, a 2 s step gives 130.3 ha at 1 h against 118.1 ha for the automatic step: 10.4 percent, against a band of 10.
  Everything else is inside (the 5 s step within 3.2 percent everywhere; the 2 s step within 7.3 percent on both bundled sites and three other seeds). A test of its own holds the finding and fails when the case comes inside the band.
- **Across engines, on real terrain, the result is not identical** (measured in November with Node 22 and Chromium 153, to be measured again): the four synthetic scenarios gave the same hash at
  every mark. Katoomba differed at 3600 s: in the Fast tier only in the last digits of the spot fires; in the Standard tier in every field, with the same burnt area, arrival times up to 1.71 s
  apart and 16 cells burnt in one and not in the other. So "the same choices give exactly the same result" holds on one JavaScript engine, not between two.
- **An observation, not a defect:** `SimStats.deadFuelMoistureMean` is NaN when the fire has burnt every burnable cell (seed 1002 burnt its whole square); the UI shows a dash.
  The fuzz allows it only then.
- **The other checks held** when they were run again on 2026-12-23 (Node 24, Linux, the 0.9.0 solver): properties, convergence, 40 fast-tier and 4 standard-tier stress cases. All figures were
  those of November (Node 22).
- **What no check can say:** that any of it matches a real fire. Finer cells and the 3-D tiers are different settings of the same model; nothing here shows which is closer. At Katoomba 30 m against
  10 m differs by tens of percent over 4 h (the desktop study's data, `studies/desktop-simulation/01-cost-vs-detail/data/convergence-diff.json`).

## Recording the results of a release

In the Linux container with the Node version of the build image, from the repository root, on a commit that holds every change of results:

1. `npm run golden:update` and read what it prints. The commit says why a value changed.
2. `FIRESIM_VALIDITY_OUT=run.jsonl SLOW=1 npx vitest run src/sim/validation/properties.test.ts src/sim/validation/convergence.test.ts src/sim/validation/fuzz.test.ts src/sim/validation/golden/golden.test.ts --reporter=json --outputFile=report.json`
3. `node scripts/validity-card.mjs --merge run.jsonl report.json 0.10.0` (the release).
4. `FIRESIM_WRITE_CROSS_ENGINE=1 npx playwright test e2e/validity-engines.spec.ts`
5. `node scripts/validity-card.mjs`, then the tests of `claims.test.ts` and `validityCard.test.ts`.

`claims.test.ts` and `golden.test.ts` fail from version 0.10.0 on when these results are missing or are those of another release.

## Places kept for other work of 0.10.0

| Claim | Waits for | When it is here |
|---|---|---|
| `C-ANNABURROO` | the comparison with the 1986 grass fires (`studies/simulation-validity/annaburroo/`) | the status changes, `cardLine` goes, `cardFires` says the result, whatever it is; the closing line of the card changes by itself |
| `C-CLIFF-EFFECT` | the measurement of what cliffs change (`studies/cliff-effect/`) | `cardLine` goes, `cardStudy` says the result |
| `C-CARDS-SAFETY` | the answers of an instructor, not the review sheet | stays a known gap, "not reviewed", until the answers are in the text |

## Not built, and why

- Hindcasts of recorded fires and a peer comparison (ELMFIRE, FARSITE): one attempt each, both refused (HTTP 403); they need data and a second program the sandbox cannot reach. Recorded as
  `C-HINDCAST-PEER`.
- A phone's JavaScript engine: the cross-engine check is Node against Chromium only.

## Docs notes (for the docs lane)

- The model card's *How sure are we?* section gained the validation card: five facts (properties, fixed scenarios, stress cases, same result in a browser, claims in the register; before the run of a release only the last one, with a line that says what is not recorded yet), "How far a finer grid
  changes the answer", a sentence about the tiers, "Not known" and a closing warning. Words: `src/ui/validityCard.ts`; figures: `src/sim/validation/card.json`.
- New commands: `npm run golden:update`, `node scripts/validity-card.mjs [--merge RUN.jsonl REPORT.json RELEASE]`, `node scripts/validity-engines-export.mjs <dir>`.
- The Help and Glossary content was not touched. The register lists places where a Help figure is not checked against the code: the intensity bands (`C-INTENSITY-BANDS`), "within an hour" (`C-LITTER-LAG`), "10 to 20 years" (`C-FUEL-RECOVERY`), the eruptive slope ("about 24 degrees" against a logistic centred at 22,
  claim `C-ERUPTIVE`) and the moisture thresholds (6 and 20 percent, `C-MOISTURE-SLOWS`).
