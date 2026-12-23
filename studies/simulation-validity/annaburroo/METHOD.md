# Annaburroo grass fires: the method

**Question.** Does FireSim give the spread speeds that were measured in the 1986 Annaburroo grass fires (CSIRO, Northern Territory)?

This page was written and committed before any FireSim speed was computed for these fires. The result is in `RESULTS.md`.

## 1. The data

Gould, Jim; Gomes Da Cruz, Miguel; Sullivan, Andrew (2023): *1986 Annaburroo Experimental Grassland Fire Data*. v3. CSIRO. Data Collection.
[10.25919/ycd3-w209](https://doi.org/10.25919/ycd3-w209). Licence: Creative Commons Attribution 4.0.

The collection is one archive of 584 MB with 127 CSV files, a text file that describes the columns, photographs and maps.
Only the CSV files and that text file were read (280 kB; the size and the checksum of each file were checked). The photographs and
the maps were not opened. The archive is not in this repository. `make-fires.mjs` makes `fires.csv`, the small table of values used here.

| File of the collection | What it holds |
|---|---|
| `Plot_Average_Data.csv` | one row for each fire (121): mean wind, moisture, curing, fuel, ignition line length, speed |
| `Burn_Period_Data.csv` | one row for each interval between two mapped fire edges (699 rows, 151 fires): time, distance, speed |
| `<fire>_2mwind.csv` | the wind at the four corners of the plot, one record every 5 seconds |
| `AWS_Data.csv` | the weather station of the site |

The portal's description gives plots from 100 m by 100 m to 300 m by 300 m, fires lit on the upwind edge, and three treatments: grass left as it was,
grass cut and left on the ground, grass cut and removed.

## 2. Which column feeds which input

| FireSim input | Column | What it is |
|---|---|---|
| Wind at 10 m | `10mWind.ms` (plot table) | m/s. **Not measured at 10 m on the plot:** the mean of four anemometers at 2 m on the plot corners, taken to 10 m by the data's authors with the wind profile of that moment. It is a mean over the fire. The ratio of 10 m to 2 m wind goes from 1.01 to 1.63 |
| Dead fuel moisture | `DFMC.%` (plot table) | %, "measured". The method of measurement is not in the files read |
| Curing | `Cure.%` (plot table) | %, estimated by eye |
| Grass state | `FuelTreat` | code 1 (E1, T1: not cut) is `natural`; codes 2 and 3 (cut, left or removed) are `grazed`, the "grazed or cut" class of the formula |
| Tree cover factor | none | 1: open grass |
| Ignition line | `IgnLnght.m` | m, from 30 to 200. All 120 fires used were lit as lines |
| Air temperature, humidity | `Temp.C`, `RH.%` | for the whole runs only |
| Fuel load | `FuelLoad.kgm2` | for the whole runs and for FireSim's own choice of the grass state (section 4) |

## 3. What "measured speed" means

- **`ROS.ms`, the observed speed. This is the measured speed of this study.** It is the mean speed of the head of the fire, from fire edges that were mapped
  from photographs taken at known times. The plot value is "generally" the mean of the intervals; the authors left some intervals out, often the first.
- **`RSS.ms`, the steady speed.** It is **not** a measurement. The authors computed it from the observed speed and the width of the head: the speed that a wide head would
  have reached. The formula was made to predict this kind of speed. It is 5 % to 52 % higher than the observed speed (19 % on average), so it is compared as well, as a second column.
- **`d_end_m / t_end_s`, the whole-fire speed.** The distance from the ignition line at the last mapped edge, divided by the time since ignition. It includes the start of the fire. It is used for the whole runs.

**Which fires had reached a steady speed?** The files do not say so with a flag. This study calls a fire *near steady* when its observed speed is at least 90 % of the authors' steady speed.
31 of the 120 fires are near steady. They are reported as a separate group.

## 4. Fires left out, and faults found in the data

- **Used: 120 fires.** `F011` is left out: it has no moisture, no ignition length and no interval rows.
- The interval table has 31 more fires that have no row in the plot table, so the authors gave them no mean speed. They are left out.
- No fire is left out because of its speed, its wind or its result.
- **Curing.** The plot table gives 100 % to every Eriachne fire. The interval table gives 85 to 100 % to the same fires. The plot table is used, because the speeds come from it. The other values are tried as a check.
- **`A081`** has a moisture of 0.7 % in the plot table and 6.8 % in the interval table; other fires of that day have 6.4 to 8.5 %. This looks like a typing error. 6.8 % is used. Rule: where the two tables differ by more than 1 point, the interval table is used. Only this fire is concerned.
- **`A012` and `C062`** are "cut" in one table and "not cut" in the other. The plot table is used.
- Fuel loads differ a little between the two tables. The plot table is used.

## 5. Level 1: the formula alone

`grassRos` of `src/fire/models/grass.ts` is called for each fire with the inputs of section 2. It is compared with the observed speed (first) and with the steady speed (second).

Reported in addition, with no pass mark:
- the same with the curing of the interval table;
- the same with the grass state that **FireSim itself** would choose. FireSim takes it from the fuel load: natural from 6 t/ha, grazed from 3 t/ha, eaten out below. The heaviest fire here has 5.9 t/ha, so FireSim would call none of them natural;
- the near-steady fires; the natural and the cut fires; the two grass species;
- a very simple rule for comparison: speed = 20 % of the 10 m wind (the rule tested by Cruz, Alexander and Kilinc 2022).

## 6. Level 2: a whole run on a flat plot

The whole program (`Simulation`, tier *fast*, wind and heat feedback as in the app) runs in Node on flat ground 3 km wide with open grass everywhere. The wind, temperature and humidity are constant. The moisture is held
at the measured value with the test hook of the validation tests. A line of the measured length is lit across the wind. Embers are off.

- **State of the grass.** `Simulation` has no input for it: it comes from the load. To give it the state of section 2, the load is raised to 6.01 t/ha for uncut grass and kept from 3.01 to 5.9 t/ha for cut grass.
- **Speed of the run.** The advance of the front on the centre line in the time `t_end_s`, divided by that time. It is counted from the edge that FireSim lights, not from the line, because FireSim lights a strip
  0.75 of a cell wide on each side. It is compared with `d_end_m / t_end_s`. The place of the front is interpolated between cell arrival times.
- **Second speed, no mark.** The speed in the second half of the time, against the observed speed.

| Set | Cell | Purpose |
|---|---|---|
| **main** | 10 m (the finest that FireSim offers, on a desktop) | carries the pass mark |
| 20 m, 30 m | 20 m and 30 m (30 m is the normal cell) | what the grid does |
| no build-up | 10 m | FireSim makes each new fire start slowly and speed up. This set takes that rule out with a patch made in the study's launcher only. It shows how much of a difference comes from the rule |
| own load | 10 m | the measured load, so that FireSim chooses the grass state |

**Is the grid too coarse?** For 30 m cells, yes: the middle fire ran 100 m, about 3 cells, and a 50 m line is less than 2 cells long. For 10 m cells it is still coarse: about 10 cells of run and 5 cells of line.
The simulated front can also not be compared in shape. FireSim is made for fires of kilometres.

**The start of the fire.** The real lines were 30 to 200 m long and most fires lasted 1 to 6 minutes. FireSim gives a line of length L a starting fraction of L / 500 m of the full speed, and then comes closer to the full speed with a constant of 0.115 per minute
(`src/fire/spread/params.ts`, `build`; marked there as a choice of FireSim, not a measurement). For a 50 m line and the middle time of 138 s this gives 10 % of the full speed at the start and 31 % at the end.
**So a large under-prediction is expected at level 2 before any run is made.**

**Sample.** All 120 fires in every set, if a trial run (made with invented inputs) shows that the total stays under 2 hours in the container. If not: the fires are sorted by wind, and every fourth one is taken, from the second.

## 7. What this cannot show

- These fires were used to make the formula. Agreement shows that it is coded and applied well. It does not show that it predicts new fires.
- It says nothing about forest, slopes, embers, or fires larger than a few hundred metres.
- The wind at 10 m was computed from 2 m, and the curing was estimated by eye. Part of any difference is in the inputs.

## 8. The pass marks (written before any comparison)

For each fire, *error* = FireSim's speed − measured speed. Three marks. **A level passes only if all three are met, on all the fires used.**

| Measure | How it is computed | Mark | Where the mark comes from |
|---|---|---|---|
| Typical error (MAPE) | mean of \|error\| / measured speed | **at most 30 %** | Cruz, Alexander and Kilinc (2022), read: these models gave "relative errors between 20 and 30%" on experimental fires with well measured inputs. The mark is the upper end |
| Bias | sum of errors / sum of measured speeds | **between −20 % and +20 %** | **a judgement:** the average must not be wrong by more than the lower end of the range above |
| Share close to the measurement | fires with \|error\| ≤ 35 % of the measured speed | **at least 68 %** | Cruz and Alexander (2013) propose 35 %, "approximately one standard deviation", as a reasonable standard. 68 % is the share inside one standard deviation. Turning it into a mark is **a judgement** |

The mean absolute error in m/s is reported too, without a mark.

- **Level 1** is judged on the **observed speed**, because the question is about measured speeds. The same three measures against the authors' steady speed are reported beside it, and the text says whether they would meet the marks.
  The formula predicts a wide head, and the steady speeds are 19 % higher on average than the observed ones. So some over-prediction of the observed speeds is expected.
- **Level 2** is judged on the *main* set, against the whole-fire speed.
- The groups, the checks and the other sets have no mark. They are for understanding.
- Nothing in FireSim or in this page's rules is changed after the result. If a fault is found in the scripts, `RESULTS.md` says what it was and gives both results.

**What was read for the marks, and what was not.**

- Cruz M.G., Alexander M.E., Kilinc M. (2022) *Wildfire Rates of Spread in Grasslands under Critical Burning Conditions*, Fire 5(2), 55, [open access](https://mdpi.com/2571-6255/5/2/55): read through a page reader. The sentence comes from its discussion, which cites an earlier paper that was not read.
- Cruz M.G., Alexander M.E. (2013) *Uncertainty associated with model predictions of surface and crown fire rates of spread*, Environmental Modelling & Software 47: **only the abstract's text, as a search result showed it.** The paper could not be reached.
- Chatelon F.J. and others (2026) *The Balbi operational model, a simplified physical model for surface fires spread. Part II*, [10.1071/WF25204](https://connectsci.au/wf/article/35/9/WF25204/275320/The-Balbi-operational-model-a-simplified-physical): read through a page reader. It says that the 1998 grass formula has a MAPE
  "between 17 and 21%" on the fires it was made from. It does not say which of the two speeds was used. This is a figure to compare with, not a mark.
- The same paper gives 21.4 % on 120 of these fires for **its own, different model**. The "about 21 percent" in FireSim's plans may come from there. It is not used as a mark.
- Cheney, Gould and Catchpole (1993, 1998), Cheney and Gould (1995) and the paper on this collection (Gould, Cruz and Sullivan 2024) could not be reached. They were not read.
