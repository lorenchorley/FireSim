# 0.10.0: is the simulation right?

The release being prepared (decisions D41 and D42, `../DECISIONS.md`). It holds the validity work, a test against real grass fires, a measurement of what cliffs change, the review sheet for the safety wording, and fixes. **Reconnect and shared runs are in `../0.11.0/`.** Section numbers are those of the first version of this page, because other pages cite them; that version, with all six lanes, is in the history at the tag `v0.9.0`.

**Order for 0.10.0.** (1) The Head fire fix, the cliff wording at Finest, the Windows tools. (2) Patches 1 and 2 of `lane-V.mbox` (properties, convergence, fuzz), **without the pinned test `F-fuzz-F1`**, which fails once the Head fire figure is right. (3) At the same time: patches 3 to 5 (reference results, cross-engine check, tiers), and patch 6 (the claims register). **Do not merge patch 3 with its stored results:** the snapshot hash covers `stats.headRos`, so the fix changes every stored hash that holds a head fire, and the stored files also demand Node 22 on Linux. Record them again after the fix, compare hashes only on the engine that recorded them, and close the known gap F1 in the register. Also at the same time, once step 1 is merged: the grass-fire test (4.6 a) and the cliff measurement (4.6 b), two separate studies that touch no file of the others, and the review sheet for the safety wording (4.6 c). (4) A fresh full run, then the card, which takes the results of 4.6 a and b. (5) An independent check, the gate, the release. The release does not wait for the instructor's answers (4.6 c). Nothing here waits for lanes B or X.

## 2. Rules for every lane

Plan section 4 (results never depend on speed, display or statistics; nothing degrades silently; honest labels; mobile ergonomics; pure modules with node tests; offline except the opt-in desktop link; budgets, with all JavaScript at 1060 kB gzip: ask before raising; the lazy chunk is how new page code fits), D34 (one solver), the 0.9.0 contract's rule that **the host's security does not get weaker**, and COMMON-060.md and COMMON-100.md. Never invent data: a number, a recorded fire or a cliff that is not in a file you can name is not used. Say what you did not run.

## 3. Lanes, owners of files

| Lane | Works on | Owns | Does not touch |
|---|---|---|---|
| **V** validity (15d) | metamorphic properties, golden scenarios, fuzz, claims register, the per-release card, the tier measurement | `src/sim/validation/*` (new files), `studies/simulation-validity/*`, `docs/validity/*`, a small generated data file and its card in the model card (`src/ui/modelInfo.ts` and the card's lazy chunk, tests) | the solver's behaviour (a failing property is reported, not fixed) |
| **G** grass fires (4.6 a) | the comparison with the Annaburroo fires | `studies/simulation-validity/annaburroo/*` | `src/` |
| **K** cliffs (4.6 b) | what cliffs change in the results | a new folder `studies/cliff-effect/` | `src/` |
| **W** wording (4.6 c) | the review sheet | `docs/validity/safety-wording-review.md` and its script | the wording itself |

## 4. The work

### 4.3 Lane V: the validity work (15d; ideas 1, 2, 3, 10, 17, 19, 20, 21, 23)

Read `studies/simulation-validity/README.md` and plan 15d. Build, each with node tests (the slow ones under `SLOW=1` like the existing validation suite; a failing property is **reported, not fixed or hidden**):
1. **Properties that must hold** (metamorphic relations, ideas 1 and 17): a terrain and wind rotated by 90 degrees give the rotated result (exactly, on square grids; say the tolerance if floating-point order needs one), more wind never slows the head, more moisture never speeds it, a firebreak never raises the burnt area, a change at time t leaves earlier results unchanged, grid and step refinement converge within a stated band on the bundled sites' small domains; run over randomised synthetic terrains (seeded), recorded with seeds.
2. **Golden scenarios** (idea 3): a small fixed set (flat and uniform slope; a ridge; the Katoomba V20 preset at 6 km for 1 h; one with a wind change) whose summaries (burnt area at set times, head rate of spread, arrival-time percentiles, ember landing percentiles, the snapshot hash) are stored in `src/sim/validation/golden/*.json` with stated tolerances, compared by a test and regenerated only by `npm run golden:update` (a script that prints a diff and refuses to run in CI mode). A change in the golden values is a change in results (D23): the commit that changes them says why.
3. **Stress and fuzz** (idea 20): random terrains, weather and ignitions including extremes; no NaN, no negative area, no runaway growth, a burnt cell never un-burns; seeded and logged.
4. **The claims register** (idea 2) `docs/validity/claims.md` (and a machine-readable `src/sim/validation/claims.json`): every number and behaviour the app shows to a person (the cards, the speeds, the slopes, the "how sure" lines), with its source, the check that covers it (a test id or none), its known error, its status (checked, partly, unchecked, **known gap**), and a pass mark written down before the check runs (idea 10). A test checks that every claim's check id exists. Do not claim a check exists that does not.
5. **The per-release validation card** (idea 23) in *How sure are we?*: generated from the register and the golden run summaries into a small data file, shown as a card with plain words: how many properties and golden scenarios pass, the convergence summary from the 15e data (30 m against 10 m differ by tens of percent on Katoomba), and the known gaps in the owner's words ("not validated against recorded fires"). Lazy chunk, small; say its kB.
6. **How far the tiers differ on real terrain with a fire** (idea 21): Node runs of Fast, Standard and High on two bundled sites for a few hours (the harness of `studies/desktop-simulation/01-cost-vs-detail/scripts`), summaries stored (a small file under `studies/simulation-validity/`), the numbers in the register and the card. One realisation per row: say so.
7. **Reproducibility across engines** (idea 19): the snapshot hash of a golden scenario from Node against the same run in a browser worker (Chromium): an e2e that fails if they differ and says by how much; if they differ, record it as a finding and give the tolerance the goldens need.
8. **Corrected on 2026-12-23: the grass-fire data can be had.** The Annaburroo collection (DOI 10.25919/ycd3-w209, CSIRO, 121 fires, CSV files in one 584 MB archive) answered from the owner's computer, public, under Creative Commons Attribution 4.0. Nothing was downloaded. These fires were used to develop the grass model FireSim uses, so a match shows that the formula is coded and applied well, not that it predicts new fires. **The test is in 0.10.0 (D42, 4.6 a).** Lane V had already read the public record on 2026-11-08 and left the decision open (`annaburroo/` in patch 5). As first written: **Not built because the data cannot be had here:** a grass-fire test against the 1986 Annaburroo experiments (idea 11), hindcasts (13) and peer comparison with ELMFIRE or FARSITE (18). Try to reach the sources once (the sandbox has a restricted proxy); if a dataset is reachable and its licence permits, say so and stop (the orchestrator decides); otherwise record in the register that it needs data. Never type in numbers from memory.

### 4.6 Added on 2026-12-23 (decision D42)

**a. A test against real grass fires (idea 11).** *Question:* does FireSim give the spread speeds that were measured in the 121 grass fires of Annaburroo (CSIRO, 1986)?
- **Start from** `studies/simulation-validity/annaburroo/` in lane V's patch 5, which holds the public record of version 1. Use version 3 (DOI 10.25919/ycd3-w209, CC BY 4.0): one 584 MB archive with CSV files, photographs and PDFs, and a 0.1 MB description of its structure. Read the description first.
- **Before any comparison:** write down which columns feed which input, which fires are left out and why, and the pass mark. Do not take the pass mark from the "about 21 percent" figure unless its paper has been read.
- **Two levels:** the grass formula alone (`src/fire/models/grass.ts`) with the measured wind, moisture and curing; then a whole run on a flat plot, which also tests the start of the fire and the grid. The plots are 100 to 300 m wide, so 30 m cells may be too coarse: say so if they are.
- **What it cannot show:** the same fires were used to develop the formula, so agreement shows that the formula is coded and applied well, not that it predicts new fires. It says nothing about forest, slopes or embers. The card must say this.
- **In the repository:** the script, a small table of the values used with the attribution, and the result. Not the archive. The claim `C-ANNABURROO` changes from known gap to the result, whatever the result is. A miss is reported, not tuned away.

**b. How much do cliffs change the results?** *Question:* the owner doubted that cliffs play a realistic role in the simulation (plan 9d). Does the way they are treated matter enough to change it?
- **Runs (in Node, no change in `src/`):** the cliff sites Katoomba, Kanangra and Grose, a fire below the escarpment, at least two winds, embers on and off, several seeds each. Three treatments, made by changing the scenario data that the runs receive: cliffs as today; no cliffs (steep ground burns like its surroundings); only bare rock stops the fire (steep and without tree cover, the rule that spike S6 carried forward).
- **Measure:** burnt area, arrival time at fixed points above the cliff, and how often the fire crosses, each compared with the spread between seeds.
- **Decide by a rule written before the runs.** If the treatments differ by no more than the seeds do, record "cliffs change little here" in the claims register and close H-sim. If they differ by more, give the owner the figures and a plan for H-sim. The measurement does not say which treatment is right: that still needs an expert (D17).
- Stored reference results are not touched: nothing in the app changes.

**c. The safety wording is reviewed by an NSW RFS instructor.** `docs/research/10-firefighter-education.md` (section 2.1 and section 11, item 1) asks for this review before release; it was never planned.
- **Agents prepare** `docs/validity/safety-wording-review.md`, made by a script from `src/explain/text.ts` so that it cannot differ from the app: each card's safety line, when the card appears, its source, and a box for "correct", "change to" or "remove". The same sheet asks the two other questions that need an instructor (spec section 16): the vegetation-to-fuel rules (item 5) and the default exposure of the belt weather kit (item 18).
- **The owner finds the instructor** and passes the sheet on. Agents contact nobody.
- **Condition:** the app is not given to beginners before the answers are in the text. Builds for the owner's own checks go on as before. Until then the card says that the safety lines have not been reviewed (claim `C-CARDS-SAFETY`, already written in lane V).
- When the answers come, they are applied in the next release, with the reviewer's role and the date. The name is recorded only if that person agrees, because the repository is public.

**d. A phone check of the desktop link before 0.11.0.** Check 12 of `../PHONE-CHECKLIST.md`: connect over real Wi-Fi, a finer run, stop the host, *Continue on this device*, and copy the statistics. The retry times, the keep-alive and the size of what is sent again in 0.11.0 are chosen from these figures. If the link does not work on the phone, fixing it comes before reconnecting. The other phone checks stay useful at any time and block nothing.

**What the owner is asked, once, before 0.10.0 starts:** the 584 MB download (a), and the long runs in a capped container (a, b and the fresh full run).

## 5. Report format, ports, gate

COMMON-060.md's format plus: the exact new strings for the docs lane, and what an independent verifier should try. Previews: V 4414, G 4415, K 4416. The release is 0.10.0, versionCode 14.
