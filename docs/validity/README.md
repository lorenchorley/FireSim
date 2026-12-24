# Validity checks (release 0.10.0, plan 15d)

What the simulation is checked against, how to run the checks, and what they found. The question behind them: **how far can a number the app shows be trusted?**
The answer so far, in one sentence: it is held to its own formulas, to published rules of thumb, to properties that must hold and to a finer run of itself,
its grass formula agrees with measured fires, **new grass fires start far too slowly**, and it is held **to no recorded bushfire, no other fire model and no measured wind over hills**.

The register of every claim is [`claims.md`](claims.md) (made from `src/sim/validation/claims.json`). The desk research and ideas are in
[`studies/simulation-validity/`](../../studies/simulation-validity/README.md).

**State.** The results of 0.10.0 are recorded (2026-12-23, Node 24, V8 13.6, Linux): the fixed scenarios (`src/sim/validation/golden/`), the full run, the browser check and the long sweep
(`src/sim/validation/results/`), and the tier comparison. The solver was not changed by any of this work.

## What is checked, and where

| Check | Files | Asks | Run |
|---|---|---|---|
| V1 to V22 (before 0.10.0) | `src/sim/validation/*.test.ts`, `src/sim/validation.test.ts` | Does the code do what the specification and published rules of thumb say? | `npx vitest run src/sim/validation/` (SLOW=1 for the slow ones) |
| **Properties** | `src/sim/validation/properties.test.ts`, `randomCases.ts`, `propertyKit.ts` | Turn the map, add wind, add moisture, add a firebreak, make a change later: must the result move the way it should? Over seeded random terrains, no reference answer. | `SLOW=1 npx vitest run src/sim/validation/properties.test.ts` |
| **Convergence** | `src/sim/validation/convergence.test.ts` | Does a smaller step or finer cells give nearly the same fire, inside a band written first? Synthetic terrain, Katoomba, Warrumbungles. | `SLOW=1 npx vitest run src/sim/validation/convergence.test.ts` |
| **Stress and fuzz** | `src/sim/validation/fuzz.test.ts`, `fuzzCases.ts` | Random terrain, weather and ignitions, extremes included: any NaN, impossible area, runaway growth, or a burnt cell that un-burns? | `SLOW=1 npx vitest run src/sim/validation/fuzz.test.ts`; a long sweep: `FUZZ_FROM`, `FUZZ_N`, `FUZZ_STD_FROM`, `FUZZ_STD_N` (see below) |
| **Golden scenarios** | `src/sim/validation/golden/` | Six fixed scenarios whose summaries and snapshot hash are stored, with the engine that recorded them: is a change in results noticed? | `npx vitest run src/sim/validation/golden/golden.test.ts`; rewrite with `npm run golden:update` (prints the diff; refuses to run when `CI` is set) |
| **Across engines** | `e2e/validity-engines.spec.ts`, `scripts/validity-engines-export.mjs` | Does the same scenario give the same snapshot in Node and in a Chromium Web Worker? | `npx playwright test e2e/validity-engines.spec.ts` (builds, serves, runs Chromium) |
| **Tiers** | `studies/simulation-validity/tiers/` | How far do Fast, Standard and High differ on real terrain with a fire? | see its README (20 rows, about half an hour) |
| **Real grass fires** | `studies/simulation-validity/annaburroo/`, figures computed in `claimsKit.ts` | Does FireSim give the speeds measured in 120 grass fires (1986)? | see its `RESULTS.md` |
| **Rules for cliffs** | `studies/cliff-effect/`, figures computed in `claimsKit.ts` | How much does the result change if a cliff is not a wall? | see its `RESULTS.md` |
| **The register and the card** | `src/sim/validation/claims.json`, `claims.test.ts`, `claimsKit.ts`, `scripts/validity-card.mjs`, `src/ui/validityCard.ts` | Does every test that a claim names exist (8 claims have no test, and say so)? Is the card made from the register and the run, with no figure typed by hand? | `node scripts/validity-card.mjs` remakes `card.json` and `claims.md` |

## The pass marks were written first

`src/sim/validation/passMarks.json` was committed **before** any property, golden, fuzz, tier or cross-engine code existed (its first commit contains nothing else). Each check
reads its number from it, so the mark tested is the mark written first (the revisions of 2026-12-23 were committed before any result was recorded on this tree). Where a mark could not be met, the file's `revisions` says what changed and why, and tells apart
a mark **set after measuring**, a **narrowing** and a **failed mark reported as a finding**. Nothing was widened to make a check pass.

## What the checks found (reported, not fixed: the solver was not touched)

- **Rotation is exact to rounding, not bit for bit.** A terrain, wind and ignition turned by 90, 180 or 270 degrees give the turned fire; the burnt cells at every 600 s mark were equal in
  all 24 turned runs but the arrival times differed by up to 0.0017 s (a few units of a 32-bit float; floating-point order). The pre-registered bit for bit mark was missed; the check asserts the
  measured 0.01 s.
- **New grass fires start far too slowly (on the unsafe side).** The comparison with 120 measured grass fires, lit as lines ([result](../../studies/simulation-validity/annaburroo/RESULTS.md)) shows it: the
  formula agrees with them, a whole run gives about 28 % of the measured speed. The cause is the slow start given to each new fire (`build` in `src/fire/spread/params.ts`), a Canadian constant for fires that start
  from a point. FireSim gives it to every new fire in every fuel, spot fires included, but only grass fires lit as lines were compared: how wrong it is for forest, or for fires that start from a point, is not known.
  Claim `C-FIRE-START`; it stands first among the known gaps on the card.
  Whether to change the rule is a decision still to be made.
- **Light grass is taken for grazed or eaten out**, because the state of the grass follows from the fuel load. On the same fires this makes the formula about 25 % too slow (`C-GRASS-STATE`).
- **A cliff is a wall, and that matters a lot.** Fire on the ground cannot climb it; only embers cross it. This is an assumption. With "only bare rock stops the fire" the burnt area after 2 hours is 1.1 to 14 times as large at
  six starts below escarpments ([result](../../studies/cliff-effect/RESULTS.md)). Which rule is nearer to real fires is not known. Claim `C-CLIFF-WALL`, second among the known gaps on the card.
- **F1, closed: the Head fire figure could be above the model's speed limit** (28.2 m/s against 6 m/s in fuzz seed 1027). Fixed in 0.10.0 (`FireSpreadModel.shown()`). The stress cases fail on it now.
- **F3, open: the Head fire tile can keep the last speed after the fire has stopped**, when it should say "no active head". It was behind F1 and stayed when F1 was fixed. In fuzz seed 1030 the tile kept 6 m/s, the limit. It happened in at least 13 of the 560 stress cases of this release. The sweep counts it and does not fail on it
  (`C-HEAD-TILE`). It is counted when a speed is shown, no cell burns, and the fire does not grow in the time that speed needs to cross 5 cells. "No cell burns" alone is not enough: a slow front can be between two cells.
- **F2: one solver step case is just outside its band.** On the synthetic terrain of seed 601, a 2 s step gives 130.3 ha at 1 h against 118.1 ha for the automatic step: 10.4 percent, against a band of 10.
  Everything else is inside (the 5 s step within 3.2 percent everywhere; the 2 s step within 7.3 percent on both bundled sites and three other seeds). A test of its own holds the finding and fails when the case comes inside the band.
- **Across engines, on real terrain, the result is nearly, not exactly, identical** (Node 24.20 and Chromium 153, 2026-12-23): five of the six fixed scenarios gave the same hash at every mark. Katoomba in the
  Standard tier differed at 3600 s, only in the last digit of one number of a spot fire (2e-16); burnt cells, arrival times, wind and moisture were equal. In November, with Node 22, it differed in every field,
  with 16 cells burnt in one and not in the other. So "the same choices give exactly the same result" holds on one JavaScript engine, not between two.
- **An observation, not a defect:** `SimStats.deadFuelMoistureMean` is NaN when the fire has burnt every burnable cell (seed 1002 burnt its whole square); the UI shows a dash.
  The fuzz allows it only then.
- **The other checks held** in the full run of 2026-12-23: properties, convergence, 40 Fast-tier and 4 Standard-tier stress cases, the fixed scenarios.
- **What no check can say:** that the simulation matches a real bushfire. Finer cells and the 3-D tiers are different settings of the same model; nothing here shows which is closer. At Katoomba 30 m against
  10 m differs by tens of percent over 4 h (the desktop study's data, `studies/desktop-simulation/01-cost-vs-detail/data/convergence-diff.json`).

## Recording the results of a release

In the Linux container with the Node version of the build image, from the repository root, on a commit that holds every change of results. The version in `package.json` does not matter: the
release is given in step 3.

1. `npm run golden:update` and read what it prints. The commit says why a value changed.
2. `FIRESIM_VALIDITY_OUT=run.jsonl SLOW=1 npx vitest run src/sim/validation/properties.test.ts src/sim/validation/convergence.test.ts src/sim/validation/fuzz.test.ts src/sim/validation/golden/golden.test.ts --reporter=json --outputFile=report.json`
3. In the same folder and with the same Node: `node scripts/validity-card.mjs --merge run.jsonl report.json 0.10.0` (the release).
4. `FIRESIM_WRITE_CROSS_ENGINE=1 npx playwright test e2e/validity-engines.spec.ts`
5. The long sweep, in parts that can run side by side: `SLOW=1 FIRESIM_VALIDITY_OUT=sweep.jsonl FUZZ_FROM=3001 FUZZ_N=125 FUZZ_STD_FROM=2001 FUZZ_STD_N=5 npx vitest run src/sim/validation/fuzz.test.ts`, and so on to seed
   3500 and 2020. Then `node scripts/validity-card.mjs --sweep sweep.jsonl YYYY-MM-DD`.
6. `node scripts/validity-card.mjs`, then the tests of `claims.test.ts` and `validityCard.test.ts`.

From version 0.10.0 on, `claims.test.ts` fails when these results are missing or are those of another minor release (0.11.0 needs its own; 0.10.1 does not). Results recorded before the version number is changed are accepted
after it, as long as no result of the solver changes: `golden.test.ts` shows that.

## Places kept for other work of 0.10.0

| Claim | Waits for | When it is here |
|---|---|---|
| `C-CARDS-SAFETY` | the answers of an instructor, not the review sheet | stays a known gap, "not reviewed", until the answers are in the text |

## Not built, and why

- Hindcasts of recorded fires and a peer comparison (ELMFIRE, FARSITE): one attempt each, both refused (HTTP 403); they need data and a second program the sandbox cannot reach. Recorded as
  `C-HINDCAST-PEER`.
- A phone's JavaScript engine: the cross-engine check is Node against Chromium only.

## Docs notes (for the docs lane)

- The model card's *How sure are we?* section gained the validation card: five facts (properties, fixed scenarios, stress cases, same result in a browser, claims in the register; before the run of a release only the last one, with a line that says what is not recorded yet), "How far a finer grid
  changes the answer", "Compared with measured fires", two sentences about the tiers and a closing warning. The block "Not known, or known to be wrong" stands at the top of the section, right after the slope warning. Words: `src/ui/validityCard.ts`; figures: `src/sim/validation/card.json`.
- New commands: `npm run golden:update`, `node scripts/validity-card.mjs [--merge RUN.jsonl REPORT.json RELEASE \| --sweep RUN.jsonl DAY]`, `node scripts/validity-engines-export.mjs <dir>`.
- The Help and Glossary content was not touched. The register lists places where a Help figure is not checked against the code: "within an hour" (`C-LITTER-LAG`), "10 to 20 years" (`C-FUEL-RECOVERY`), the eruptive slope ("about 24 degrees" against a logistic centred at 22,
  claim `C-ERUPTIVE`) and the moisture thresholds (6 and 20 percent, `C-MOISTURE-SLOWS`).
