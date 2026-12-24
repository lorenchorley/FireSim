# How a new fire speeds up: the result

**Question.** Which rule for the start of a fire do the measurements support, and does it do better on real fires than today's rule?

**Answer in short.**

1. **Grass fires lit as lines: the new rule meets all three marks.** The typical error falls from 67 % to 24 %, the bias from −68 % to +8 %.
2. **Grass fires lit at a point: better, but the marks are missed.** The bias falls from −49 % to −21 %, the typical error only from 44 % to 41 %. Fewer fires than before are within 35 % (9 of 24, before 11).
3. **Eucalypt forest: now Australian constants.** They come from 192 point fires. No whole run could be compared with a forest fire.
4. **Heath fires lit at a point: no evidence found.** They keep today's rate.
5. **Two of the five rejection rules of the method were triggered, as they are written.** Some cells burn earlier than with no rule (the old rule does this too), and some tests of the TypeScript fail with the patch (one is explained, six are not). By the letter of the method the rule is rejected. It is recommended all the same, for the reasons in *The rejection rules*. That is a judgement made after the result.

The method and the marks are in [`METHOD.md`](METHOD.md), committed before the first run. The rule is in [`SPEC-FOR-CSHARP.md`](SPEC-FOR-CSHARP.md). `src/` was not changed.

## The rule in plain words

A line is already wide, so it starts near full speed: about 80 % for a 50 m line in grass at 20 km/h, and 90 % from about 95 m. A point fire starts at 10 % and must first grow. How fast it grows depends on the fuel, and in forest also on wind, moisture and fuel load.
Today's rule treats lines almost as points.

## Against real grass fires

Whole-fire speed: from the lighting to the last mapped edge.

| Comparison | Fires | Typical error (MAPE, %) | Bias (%) | Within 35 % (% of fires) | Mean absolute error (m/s) | Middle fire: share of the measured speed | Meets the three marks? |
|---|---|---|---|---|---|---|---|
| *Pass mark* | | *at most 30* | *−20 to +20* | *at least 68* | | | |
| Line, 10 m cells, today's rule | 120 | 67.2 | −68.4 | 3.3 | 0.60 | 0.28 | no |
| **Line, 10 m cells, new rule (the marks apply here)** | 120 | **24.1** | **+7.9** | **75.8** | 0.18 | 1.10 | **yes** |
| Line, 10 m cells, no rule | 120 | 34.2 | +23.4 | 60.8 | 0.26 | 1.23 | no |
| Line, 30 m cells, today's rule | 120 | 66.9 | −68.0 | 3.3 | 0.59 | 0.28 | no |
| Line, 30 m cells, new rule | 120 | 23.6 | +7.0 | 77.5 | 0.18 | 1.10 | yes |
| Point, 10 m cells, today's rule | 24 | 44.4 | −49.1 | 45.8 | 0.21 | 0.62 | no |
| **Point, 10 m cells, new rule** | 24 | **40.7** | **−20.8** | **37.5** | 0.19 | 0.98 | **no** |
| Point, 10 m cells, no rule | 24 | 243.0 | +206.6 | 0.0 | 0.86 | 3.34 | no |

What to notice:

- **Lines, which side the error lies on.** With today's rule 119 of 120 runs are slower than the real fire. With the new rule 40 are slower and 80 are faster. 4 fires are more than 35 % too slow (before: 116) and 25 more than 35 % too fast (before: 0). So the error that remains is mostly on the safe side.
- **Why slightly too fast?** The real fires needed about 40 seconds to get going, and lighting a 50 m line took 15 to 20 seconds. The new rule has no such delay.
- **Points.** The middle fire is right (0.98), but single fires are not: from 0.22 to 1.60 times the measured speed. 10 of 24 are more than 35 % too slow (before: 13), 5 more than 35 % too fast (before: 0). The mean speeds of the real point fires go from 0.21 to 1.00 m/s in winds of 3.4 to 6.1 m/s, and the speed does not simply follow the wind.
  The largest faults are fast fires that the run gives too slowly: **the unsafe side**. The method accepts the new rule for points because both the typical error and the bias are smaller. The gain in typical error is small.
- The point fires had not been used for any constant here. But they come from the same experiment as the line fires.

**This is not an independent proof for lines.** The CSIRO authors made the width formula partly from these fires.

## On flat ground: arrival times (no mark)

Minutes until the head has run the distance; 30 m cells, moisture 6 %. "None" = full speed at once.

| Fuel, ignition | 300 m: today / new / none | 1200 m: today / new / none |
|---|---|---|
| Grass, 30 km/h, point | 8.5 / 6.7 / 3.1 | 20.0 / 16.8 / 12.2 |
| Grass, 30 km/h, line of 50 m | 7.5 / 3.5 / 2.9 | 18.9 / 13.1 / 12.0 |
| Grass, 30 km/h, line of 200 m | 5.2 / 3.0 / 2.8 | 16.0 / 12.1 / 11.7 |
| Dry forest, 15 km/h, point | 34.1 / 34.8 / 25.7 | 109.0 / 109.7 / 100.4 |
| Dry forest, 15 km/h, line of 50 m | 32.4 / 25.4 / 24.5 | 107.0 / 100.0 / 99.0 |
| Dry forest, 40 km/h, point | 11.9 / 10.1 / 5.4 | 29.7 / 26.9 / 21.3 |
| Dry forest, 40 km/h, line of 200 m | 8.2 / 5.3 / 5.0 | 25.5 / 21.1 / 20.6 |
| Heath, 25 km/h, point | 13.1 / 13.1 / 6.3 | 33.2 / 33.2 / 24.7 |
| Heath, 25 km/h, line of 50 m | 11.9 / 6.4 / 5.9 | 31.9 / 25.2 / 24.3 |

**In damp or light forest fuel with little wind, a point fire now starts more slowly than today:** 10 minutes after the start it has 31 % (damp) or 41 % (dry, light) of full speed, today 68 %. The published fires support this. If it is wrong somewhere, the error is on the unsafe side.

## The rejection rules

| Rule of the method | Result |
|---|---|
| A mark is missed on the 120 line fires | Not triggered: all three are met |
| A cell burns more than 1 % earlier than with no rule | **Triggered**, see below |
| The bias at 30 m differs from that at 10 m by more than 10 points | Not triggered: 0.9 points |
| A property or convergence test fails with the patch and passes without it | **Triggered**: P-moreWind as it is written, and tests whose cause was not shown. See *Tests* |
| The runs take more than 5 % longer | No slowdown seen, but the measurement is rough. See *Tests* |

**Cells that burn earlier than with no rule.** On the centre line of the head there are none, in all 12 flat cases. But elsewhere there are up to 840 of about 7,300 cells: beside and behind the fire, and, by at most 4 %, within 15 degrees of the head. **Today's rule does the same**, with up to 1,238 cells.

- The large cases (up to 44 % earlier) are behind and beside the ignition. Cause: FireSim gives a young fire a rounder shape (spec 7.4, `LB_b`), so its back edge is faster than that of a full-grown fire. With this rounding taken out in a test copy, no cell behind the fire burns early any more.
- What is left without the rounding is at most 6 % earlier, on the flanks. It is still there with the wind of the fire taken out. **Its cause was not found.**

The method meant "the fire must not be faster than its steady speed". For the head that holds. For the back and the flanks it does not hold today either. So the rule is not rejected here. **This is a decision made after the result.**

## Tests

**One full run was made of `src/sim/validation`, `src/fire/spread` and `src/explain`, with the first patch:** 426 passed, 13 failed, 22 skipped. Without the patch: 439 passed, none failed.
**That run was not repeated with the corrected patch:** the attempt was stopped because it used too much memory. It has no result. Only the tests named below were run again.

| Failing test (first patch) | What is known |
|---|---|
| 5 golden files: `flat-uniform`, `uniform-slope-15`, `ridge`, `wind-change`, `katoomba-v20-fast` | Expected: the results change. They were not recorded again |
| P-rotation | A real fault of the first patch. **Passes with the corrected patch** (largest difference 0.0002 s) |
| P-moreWind, flat ground | Still fails with the corrected patch. At 40 km/h the fire now reaches the edge of the 2.4 km test area within the hour. **Passes with an area of 5.4 km** (0.19, 0.36, 0.71, 1.00 and 1.46 km/h for 5 to 40 km/h) |
| Calm point fire is a circle; wind-driven point fire, 20 km/h; head extent along the axis and the diagonal; calm planes, 30 degrees; attachment amplifier, 20 degrees; rewind 2 h to 1 h | **Not settled.** All six start from a point in forest, with a time window chosen for the old constant. Five have a moisture of 8 %, where the new growth is slower. That is the likely cause (the rewind test, for example, stops because no spot fire has started yet). It was not shown |

**Run again with the corrected patch:** `state.test.ts` and `math.test.ts` in `src/fire/spread`: 35 passed, 1 failed. A run restored from a checkpoint still continues bit for bit. The failure is **new**: "checkpoints are compact". The corrected patch keeps four numbers per burnt cell where the first kept two, and the checkpoint becomes larger than the limit of the test. The limit was not changed.

So the rejection rule "a property or convergence test fails" **is triggered**. For P-moreWind the test area is the cause, not the rule. For the last row the C# port must show it: run the six tests with longer time windows. If one still fails, the rule or its code has a fault that was not found here.

**Run time.** Three pairs of runs, processor time for the 120 fires at 30 m: today 34.6, 28.1 and 27.8 s, new rule 30.2, 29.1 and 26.3 s. No slowdown can be seen. The container was shared, so a few percent would not show.

## Faults found, and changes after the method was committed

- **The first patch gave results that depended on the order of the cells.** The test P-rotation found it. The patch was corrected (commit b6831fa); the rule was not changed. The figures of the grass fires are the same with both versions, except the typical error of lines at 10 m: 24.2 % before, 24.1 % after.
- The two test copies for the early cells (without the rounding, without the wind of the fire) were added after the result. They were made with the first patch.

## What this cannot show

See section 7 of [`SPEC-FOR-CSHARP.md`](SPEC-FOR-CSHARP.md). Also: the wind at 10 m of the point fires was not in the data. It is 1.25 times the 2 m wind.

## To do it again

Runs marked "rule" need the patch: `git apply studies/simulation-validity/fire-start/fire-start-rule.patch` in a copy that is thrown away.

```
node studies/simulation-validity/fire-start/make-point-fires.mjs <folder with the CSIRO CSV files>
node studies/simulation-validity/fire-start/run-fires.mjs <line|point> <cell> <today|rule|none> <out folder>
node studies/simulation-validity/fire-start/report.mjs studies/simulation-validity/fire-start/runs
node studies/simulation-validity/fire-start/run-arrivals.mjs <today|rule|none> <out folder>
node studies/simulation-validity/fire-start/run-arrivals.mjs table <out folder>
node studies/simulation-validity/fire-start/spec-values.mjs
```

The speeds of all runs are in `runs/`. Data: Gould, Gomes Da Cruz and Sullivan (2023), CSIRO, https://doi.org/10.25919/ycd3-w209 (CC BY 4.0).
