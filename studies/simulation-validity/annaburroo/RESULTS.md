# Annaburroo grass fires: the result

**Question.** Does FireSim give the spread speeds that were measured in the 1986 Annaburroo grass fires (CSIRO)?

**Answer in short.**

1. **The grass formula: yes.** With the measured wind, moisture and curing it meets the three pass marks on 120 fires. The typical error is 24 %.
2. **A whole FireSim run: no.** It gives about **a quarter to a third** of the measured speed (middle value 28 %). It misses all three marks by a wide margin.
3. **The cause of the miss is one rule: the slow start that FireSim gives to every new fire.** Without that rule the same runs give the speed of the formula. The size of the cells is not the cause.
4. **A second weakness:** left to itself, FireSim takes these grasses for grazed or eaten out, because it decides from the fuel load. The formula then gives speeds that are 25 % too low on average.

The method, the pass marks and the fires left out are in [`METHOD.md`](METHOD.md), committed before the comparison.

## Level 1: the formula alone

| Comparison | Fires | Typical error (MAPE, %) | Bias (%) | Within 35 % (% of fires) | Mean absolute error (m/s) | Meets the three marks? |
|---|---|---|---|---|---|---|
| *Pass mark* | | *at most 30* | *−20 to +20* | *at least 68* | | |
| **Formula, observed speed (the mark applies here)** | 120 | **23.9** | **+0.5** | **82.5** | 0.24 | **yes** |
| Formula, authors' steady speed | 120 | 21.5 | −15.2 | 83.3 | 0.29 | yes |
| Formula, observed speed, near-steady fires | 31 | 17.1 | −9.4 | 96.8 | 0.22 | yes |
| Formula, observed speed, uncut grass | 69 | 24.6 | −1.0 | 84.1 | 0.26 | yes |
| Formula, observed speed, cut grass | 51 | 22.9 | +3.2 | 80.4 | 0.22 | yes |
| Formula, steady speed, uncut grass | 69 | 21.6 | −13.2 | 85.5 | 0.29 | yes |
| Formula, steady speed, cut grass | 51 | 21.3 | −18.5 | 80.4 | 0.28 | yes |
| Formula, observed speed, Eriachne | 70 | 23.8 | +2.6 | 81.4 | 0.25 | yes |
| Formula, observed speed, Themeda | 50 | 24.0 | −3.1 | 84.0 | 0.22 | yes |
| Curing of the interval table, observed speed | 120 | 23.3 | −2.4 | 79.2 | 0.24 | yes |
| Curing of the interval table, steady speed | 120 | 22.5 | −17.7 | 81.7 | 0.31 | yes |
| **Grass state chosen by FireSim from the load**, observed speed | 120 | 32.4 | −25.2 | 58.3 | 0.36 | **no** |
| Grass state chosen by FireSim from the load, steady speed | 120 | 36.6 | −36.9 | 47.5 | 0.50 | no |
| Simple rule: 20 % of the wind, observed speed | 120 | 27.6 | −2.0 | 68.3 | 0.29 | yes |
| Simple rule: 20 % of the wind, steady speed | 120 | 23.2 | −17.4 | 74.2 | 0.32 | yes |

![The formula against the observed speed, 120 fires](figure-1-formula.svg)

What to notice:

- **The marks are not hard to meet.** The very simple rule "20 % of the wind" meets them too, only just for the share within 35 %. So a pass means "as good as is normal for such formulas", not "precise". For one single fire, an error of a third is common; the two worst are more than twice too fast.
- **An expectation was wrong.** `METHOD.md` expected speeds above the observed ones, because the formula is meant for wide heads. There is no such excess. Against the authors' steady speed, which the formula is meant to predict,
  FireSim's formula is 15 % too low on average. The cause was not looked for.
- A published paper gives 17 to 21 % typical error for this formula on these fires (Chatelon and others 2026, see `METHOD.md`). The 21.5 % found here against the steady speed is close to its upper end. The paper does not say which speed it used.

## Level 2: whole runs on a flat plot

Speed from the lighting to the last mapped edge. All 120 fires were run in every set.

| Comparison | Fires | Typical error (MAPE, %) | Bias (%) | Within 35 % (% of fires) | Mean absolute error (m/s) | Meets the three marks? |
|---|---|---|---|---|---|---|
| *Pass mark* | | *at most 30* | *−20 to +20* | *at least 68* | | |
| **10 m cells (the mark applies here)** | 120 | **67.2** | **−68.4** | **3.3** | 0.60 | **no** |
| 20 m cells | 120 | 67.0 | −68.2 | 3.3 | 0.60 | no |
| 30 m cells | 120 | 66.9 | −68.0 | 3.3 | 0.59 | no |
| 10 m cells, near-steady fires | 31 | 55.6 | −56.3 | 6.5 | 0.57 | no |
| 10 m cells, line of 100 m or more | 34 | 55.7 | −57.2 | 5.9 | 0.62 | no |
| 10 m cells, state chosen by FireSim from the load | 120 | 75.1 | −76.7 | 1.7 | 0.67 | no |
| *Diagnosis:* 10 m cells, slow start taken out | 120 | 34.2 | +23.4 | 60.8 | 0.26 | no |

![Whole runs against the measured speed, with and without the slow start](figure-2-whole-runs.svg)

Speed in the second half of each fire, against the observed speed (no mark):

| Comparison | Typical error (MAPE, %) | Bias (%) | Within 35 % (% of fires) |
|---|---|---|---|
| 10 m cells | 68.4 | −70.0 | 2.5 |
| 20 m cells | 69.4 | −70.8 | 2.5 |
| 30 m cells | 70.5 | −71.6 | 1.7 |
| 10 m cells, state chosen by FireSim from the load | 76.2 | −78.0 | 0.8 |
| *Diagnosis:* 10 m cells, slow start taken out | 23.3 | −1.4 | 81.7 |

### Why the runs are too slow

FireSim makes each new fire start at a fraction of its full speed and come closer to it with a constant of 0.115 per minute. That constant is Canadian, for fires that start from a point.
FireSim's own research notes call it a placeholder: "There is no Australian model" (`docs/research/03-australian-fire-models.md`, open question 5).
With it, a new fire needs about 20 minutes to reach 90 % of its full speed. These fires lasted 1 to 7 minutes.

- With the rule taken out, the run gives the formula's speed: 0.95 to 1.00 times, middle value 0.995. The wind in the run is the wind that was given. **So the grid, the front tracking and the wind feedback add almost no error here.**
- With the rule taken out, the speed over the *whole* fire is 23 % too high, because real fires do start more slowly. But the slow part is short. The next table was added after the result, to describe it (`start-of-fire.mjs`):

| Time since ignition (s) | Intervals | Real fires: speed / mean speed of the fire (middle value) | FireSim's rule: share of full speed (middle value) |
|---|---|---|---|
| 0 to 20 | 87 | 0.46 | 0.13 |
| 20 to 40 | 70 | 0.73 | 0.17 |
| 40 to 60 | 90 | 0.98 | 0.19 |
| 60 to 90 | 106 | 1.03 | 0.23 |
| 90 to 120 | 87 | 1.02 | 0.28 |
| 120 to 180 | 82 | 0.89 | 0.37 |
| 180 to 400 | 54 | 0.92 | 0.48 |

**These grass fires, lit as lines of 30 to 200 m, reached their mean speed in about one minute.** The rule gives them 19 % of it at that time.

**Why it matters.** The error is on the unsafe side: for the first minutes, a new grass fire in FireSim runs much slower than these real ones did.
A learner can draw such a line in the app (*Draw a line*). Nothing was changed in FireSim. Whether to change the rule, and to what, is a separate decision.

## What this cannot show

- **These fires were used to make the formula.** Level 1 shows that the formula is coded and applied well. It does not show that it predicts new fires.
- Nothing about forest, slopes, embers, or large fires. A fire that has burnt for more than about 20 minutes is no longer slowed by the rule; these data do not test it.
- **Nothing about fires that start from a point,** such as spot fires. All the fires used were lit as lines. The files read do not say how long the lighting of a line took.
- Even 10 m cells are coarse for these plots: the middle fire ran 10 cells. The speed did not suffer. The shape of the fire was not compared.
- The 10 m wind was computed by the authors from 2 m, curing was estimated by eye, and the two source tables do not agree everywhere (`METHOD.md`, section 4). Part of the error is in the inputs.
- In the whole runs the grass state was imposed through the load, and the moisture through a test hook. In the app both are worked out by FireSim, which can add error.

## Changes to the method after it was committed

- The loads used to impose the grass state are 6.01 and 3.01 t/ha, not 6 and 3. Split over two layers, 6 and 3 round to just under the limit. The script's own check found it. It stopped before it wrote any result.
- Each run stops when the next cell has burnt, not a fixed time after the last mapped edge. On a trial with invented inputs, the results were the same to the last digit.
- `start-of-fire.mjs` was added after the result.

## To do it again

Get `Plot_Average_Data.csv` and `Burn_Period_Data.csv` from the collection ([10.25919/ycd3-w209](https://doi.org/10.25919/ycd3-w209)). They are needed only for the first and the last line. From the root of the repository:

```
node studies/simulation-validity/annaburroo/make-fires.mjs <folder with the CSV files>
node studies/simulation-validity/annaburroo/compare-formula.mjs
node studies/simulation-validity/annaburroo/compare-runs.mjs run <main|cell20|cell30|nobuild|ownload> <out folder>
node studies/simulation-validity/annaburroo/report-runs.mjs <out folder>
node studies/simulation-validity/annaburroo/figures.mjs
node studies/simulation-validity/annaburroo/start-of-fire.mjs <folder with the CSV files>
```

The runs were made on Node 24 in a Linux container, one core, 1 to 7 minutes for each set.

**Data:** Gould, Jim; Gomes Da Cruz, Miguel; Sullivan, Andrew (2023): *1986 Annaburroo Experimental Grassland Fire Data*. v3. CSIRO. Data Collection. https://doi.org/10.25919/ycd3-w209 (CC BY 4.0).
`fires.csv` is a selection of their values. `level1.csv` and `level2.csv` hold their speeds beside FireSim's.
