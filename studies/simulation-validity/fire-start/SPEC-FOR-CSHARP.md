# How a new fire speeds up: specification for the C# port

This page says what to build. Why, with the sources: [`METHOD.md`](METHOD.md). How well it does: [`RESULTS.md`](RESULTS.md).
The TypeScript app is frozen and keeps the old rule. A working TypeScript version is in [`fire-start-rule.patch`](fire-start-rule.patch); it was used for every figure below.

**Order of work.** This rule changes the results of every run. If the port is first checked against the TypeScript golden files, port the old rule first, show that the results agree, and then switch to this one.

## 1. The rule in words

A fire does not start at its full speed. How far it is from full speed depends on **how wide it already is** and **how long it has burnt**.

- A **line** is wide from the first moment. It starts near full speed.
- A **point** (also a spot fire) starts at 10 % and grows. In grass it needs about 7.5 minutes to reach 80 % of full speed. In eucalypt forest it needs 9 minutes in wind and up to 43 minutes in damp, calm conditions.
- The fire never gets more than 100 % of the steady speed that the spread formula gives.

The old rule treats lines almost as points. Its constant (0.115 per minute) comes from the Canadian FBP system, which uses it for point fires only and gives a line its full speed at once.

## 2. Equations

`G` is the growth number of the fire at a place (no unit, 0 or more). `b` is the share of full speed.

```
b      = max(minShare, 1 − exp(−G))
G(t)   = G(t1) + k · (t − t1) / 60            t in s, k in 1/min
G0     = min(−ln(1 − maxStartShare), start(family, W, U10, k))     at the ignition time
G0     = 0                                      if W = 0
```

**Width W (m)** of an ignition: 0 for a point and for every spot fire or debris fire. For a line or an area: the greatest distance between any two of its points.

**Start value**

```
grass         U2 = min(u2Max, U10 / u10PerU2)                       U10 in m/s
              start = −ln(1 − exp(−(c0 + c1 · U2) / W))
forest, pine  start = k · widthAge · W / widthAgeWidth
heath         start = −ln(1 − 1 / (1 + A · exp(−B · W²)))
```

**Growth rate k (1/min)**

```
grass   k = kGrass
heath   k = kHeath
pine    k = kPine
forest  U15  = U10 / max(1, WRF)                                    m/s; WRF = wind reduction factor of the cell
        kLow = moisture > dampLimit ? kDamp : fineLoad > heavyLimit ? kDryHeavy : kDryLight
        w    = clamp((U15 − lowWind) / (highWind − lowWind), 0, 1)
        k    = kLow + (kWindy − kLow) · w
eruptive regime (A·E > 0.3): k is multiplied by eruptiveFactor
```

`fineLoad` = surface load + near-surface load. `moisture` = dead fuel moisture. `U10`, `moisture` and `WRF` are those that the spread formula uses for the same cell at the same time. "Forest" is the family `vesta2`, wet forest included.

## 3. Parameters

"Paper" = taken from a publication. "Judgement" = chosen here; the reason is in `METHOD.md`, section 2. "As today" = the value of the TypeScript app, with no new evidence.

| Name | Value | Unit | Source |
|---|---|---|---|
| minShare | 0.1 | – | as today |
| maxStartShare | 0.9 | – | as today |
| eruptiveFactor | 2 | – | as today |
| c0 | 0.859 | m | paper, second hand: Cheney, Gould and Catchpole (1998). Checked here on 121 pairs of the CSIRO data |
| c1 | 2.036 | s | the same |
| u10PerU2 | 1.25 | – | middle value of the CSIRO data (121 fires) |
| u2Max | 7.1 | m/s | strongest wind in the CSIRO data; to hold the value above it is a judgement |
| kGrass | 0.215 | 1/min | judgement on a paper: "5–10 min" for point fires in grass (Cheney and Gould 1995, cited by Gould and Sullivan 2026), read as the time to 80 %, middle 7.5 min |
| kDryLight | 0.052 | 1/min | paper: Gould and Sullivan (2026), table 5 (standard error 0.007) |
| kDryHeavy | 0.106 | 1/min | the same (0.028) |
| kDamp | 0.037 | 1/min | the same (0.007) |
| kWindy | 0.18 | 1/min | the same: weighted mean of 0.187 (0.119), 0.248 (0.320) and 0.175 (0.073) |
| dampLimit | 7.5 | % | the same: limit of its classes |
| heavyLimit | 12.5 | t/ha | the same: 1.25 kg/m² |
| lowWind, highWind | 1.2, 2.6 | m/s at 1.5 m in the forest | the same: mean winds of its two classes. The straight line between them is a judgement |
| widthAge, widthAgeWidth | 23, 50 | min, m | paper, second hand: Gould and others (1996), in Gould and Sullivan (2026). That it is proportional to W is a judgement. For pine it is an assumption |
| A, B | 9, 0.00316 | –, 1/m² | paper, second hand: Anderson and others (2015), equation repeated in *Fire* 5(2), 46 |
| kHeath, kPine | 0.115 | 1/min | as today |

Full references are in `METHOD.md`, section 1.

## 4. State, and where it plugs in

Each cell keeps `G` and the time at which it was computed. Both belong to the checkpoint. The old `origin` can stay for the age of the fire (`ageAt`), but it no longer sets the speed. For a line, the old code sets `origin` earlier than the real lighting time, to imitate a head start. The patch still does that. The port should store the real time instead.

| Step | Today in `src/fire/spread` | With this rule |
|---|---|---|
| Parameters | `params.ts`, `SPREAD_PARAMS.build` | section 3 |
| Share, start value, rate | `math.ts`, `buildFraction`, `lineIgnitionOrigin` | three pure functions: `ShareOf(G)`, `HeadStart(...)`, `GrowthRate(...)` |
| Ignition by the user | `FireSpreadModel.ts`, `ignite` | works out `W`; marks the lit cells and the cells close to them "lit at time t with width W" |
| Spot and debris fires | `igniteAt` | `W = 0` |
| First use of a lit cell | `processPendingIgnitions` (the wind is known here) | turns `W` into `G0` with the wind, moisture and fuel of the cell |
| Each preparation of a cell | `computeCell`, block "§7.8 build-up", and `originEstimate` | `G` from the neighbours (below), then `b` |
| Storing | `prepareCell` | stores `G` and the time |
| Using `b` | `ellipseSpeeds` (head, back, flank and the shape) | unchanged |
| Explanation | `SpreadFactors.build`, `explainCell.ts` | unchanged: it still receives `b` |

**G of a cell at time t**

1. A burnt cell keeps its own value and adds `k · dt`.
2. Otherwise: the **largest** value among the burnt cells of the 8 neighbours, each increased by `k · dt` since it was stored, with the `k` of the receiving cell.
3. No burnt neighbour: the largest among its own value and those of the unburnt neighbours.
4. No fire lit yet: `b = 1` (the explanation describes a developed fire).

So where two fires meet, the more developed one decides. A change of wind, moisture or fuel changes `k` from then on. It never takes growth away.

**Important: compute first, store afterwards.** All cells of one pass must read the values from *before* the pass. The first version of the patch did not. Its results then depended on the order of the cells, and the property test P-rotation failed. The patch now stores the previous pair as well. That makes four numbers per cell, and the checkpoint goes over the size limit of the test "checkpoints are compact". A separate buffer for the pass should avoid this; it was not tried.

## 5. Values for a unit test

`b at t` = the share, `t` minutes after the ignition, with constant conditions. Printed by [`spec-values.mjs`](spec-values.mjs) from the patched TypeScript. Tolerance: 0.000001.

| # | Family | U10 (km/h) | WRF | Moisture (%) | Fine load (t/ha) | W (m) | Eruptive | t (min) | k (1/min) | G0 | b at t |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | grass | 20 | 1 | 6 | 4 | 0 | no | 0 | 0.215000 | 0.000000 | 0.100000 |
| 2 | grass | 20 | 1 | 6 | 4 | 0 | no | 5 | 0.215000 | 0.000000 | 0.658702 |
| 3 | grass | 20 | 1 | 6 | 4 | 0 | no | 10 | 0.215000 | 0.000000 | 0.883516 |
| 4 | grass | 20 | 1 | 6 | 4 | 30 | no | 0 | 0.215000 | 1.268457 | 0.718735 |
| 5 | grass | 20 | 1 | 6 | 4 | 50 | no | 0 | 0.215000 | 1.716135 | 0.820240 |
| 6 | grass | 20 | 1 | 6 | 4 | 50 | no | 2 | 0.215000 | 1.716135 | 0.883065 |
| 7 | grass | 20 | 1 | 6 | 4 | 200 | no | 0 | 0.215000 | 2.302585 | 0.900000 |
| 8 | grass | 60 | 1 | 6 | 4 | 50 | no | 0 | 0.215000 | 1.332456 | 0.736172 |
| 9 | grass | 90 | 1 | 6 | 4 | 50 | no | 0 | 0.215000 | 1.332456 | 0.736172 |
| 10 | forest | 10 | 3 | 6 | 10 | 0 | no | 10 | 0.052000 | 0.000000 | 0.405479 |
| 11 | forest | 10 | 3 | 6 | 15 | 0 | no | 10 | 0.106000 | 0.000000 | 0.653544 |
| 12 | forest | 10 | 3 | 10 | 15 | 0 | no | 10 | 0.037000 | 0.000000 | 0.309266 |
| 13 | forest | 20 | 3 | 6 | 15 | 0 | no | 10 | 0.140455 | 0.000000 | 0.754523 |
| 14 | forest | 40 | 3 | 6 | 15 | 0 | no | 10 | 0.180000 | 0.000000 | 0.834701 |
| 15 | forest | 40 | 3 | 6 | 15 | 0 | yes | 10 | 0.360000 | 0.000000 | 0.972676 |
| 16 | forest | 20 | 3 | 6 | 15 | 20 | no | 0 | 0.140455 | 1.292186 | 0.725330 |
| 17 | forest | 20 | 3 | 6 | 15 | 50 | no | 0 | 0.140455 | 2.302585 | 0.900000 |
| 18 | forest | 20 | 3 | 6 | 15 | 20 | no | 5 | 0.140455 | 1.292186 | 0.863913 |
| 19 | heath | 25 | 1.2 | 8 | 10 | 0 | no | 10 | 0.115000 | 0.000000 | 0.683363 |
| 20 | heath | 25 | 1.2 | 8 | 10 | 10 | no | 0 | 0.115000 | 0.141850 | 0.132248 |
| 21 | heath | 25 | 1.2 | 8 | 10 | 20 | no | 0 | 0.115000 | 0.331663 | 0.282271 |
| 22 | heath | 25 | 1.2 | 8 | 10 | 30 | no | 0 | 0.115000 | 1.067938 | 0.656283 |
| 23 | heath | 25 | 1.2 | 8 | 10 | 50 | no | 0 | 0.115000 | 2.302585 | 0.900000 |
| 24 | pine | 25 | 3 | 8 | 10 | 0 | no | 10 | 0.115000 | 0.000000 | 0.683363 |
| 25 | pine | 25 | 3 | 8 | 10 | 20 | no | 0 | 0.115000 | 1.058000 | 0.652851 |
| 26 | pine | 25 | 3 | 8 | 10 | 50 | no | 0 | 0.115000 | 2.302585 | 0.900000 |

More things a test should hold:

- `b` never goes down with time, never below 0.1 and never above 1.
- A wider line never starts slower (same fuel and weather).
- Turning the map by a quarter turn turns the result (P-rotation). This catches the fault described in section 4.
- A line without length gives exactly the run of a point.
- A run restored from a checkpoint continues exactly as the run without a stop.

## 6. Before and after

Whole runs on the CSIRO grass fires of Annaburroo, 10 m cells. The marks were fixed and committed before the runs.

| Fires | Rule | Typical error (at most 30 %) | Bias (within 20 %) | Within 35 % (at least 68 %) | Marks met? |
|---|---|---|---|---|---|
| 120, lit as lines of 30 to 200 m | old | 67.2 % | −68.4 % | 3.3 % | no |
| the same | **new** | **24.1 %** | **+7.9 %** | **75.8 %** | **yes** |
| 24, lit at a point | old | 44.4 % | −49.1 % | 45.8 % | no |
| the same | **new** | **40.7 %** | **−20.8 %** | **37.5 %** | **no** |

With 30 m cells the lines give 23.6 %, +7.0 % and 77.5 %. The speeds of every run are in [`runs/`](runs/); [`report.mjs`](report.mjs) prints these figures from them. A C# port can run the same fires (`../annaburroo/fires.csv`, `point-fires.csv`) and compare.

**Lines are not an independent proof:** the CSIRO authors made the width formula partly from these fires.

**Two rejection rules of the method were triggered, as they are written.** First, some tests fail with the patch (next paragraph). Second, beside and behind the fire, some cells burn earlier than with no slow start. The old rule does this too. The main cause is the rounder shape of a young fire in `ellipseSpeeds` (`LB_b`), which this rule leaves as it is. Straight ahead of the ignition the fire never arrives earlier. That the rule is still recommended is a judgement made after the result. Details in `RESULTS.md`.

**Tests of the TypeScript that need attention in the port.** Five golden files change. Six tests start a forest fire from a point and use time windows chosen for the old constant; they failed with the first patch and the cause was not shown. P-moreWind needs a larger area (5.4 km). `lineIgnitionOrigin` and its test state the old rule. The list is in `RESULTS.md`, section *Tests*.

## 7. What is not established

- **Heath, point fires:** no measurement was found. The rate is still the Canadian one.
- **Forest and heath, whole runs:** compared with no fire. The forest rates come from fires in mild conditions (wind up to 4.8 m/s in the forest). The windy value is poorly known: its standard errors are 40 % to 130 % of the value.
- **Grass, point fires:** the marks are missed even with the new rule. The real fires differ widely from each other in nearly the same wind.
- **Forest lines:** the start value rests on one comparison, second hand.
- **The angle of the line.** `W` is the full length, also for a line lit along the wind, whose head is narrow. The run is then too fast at first (the safe side).
- **The first half minute of a line fire.** Real fires need it to get going, partly because lighting the line takes time. The rule has no such delay (the safe side).
- **The doubling in the eruptive regime** was not studied.
- **Slope.** None of the sources used has a slope term.
- **Large cells.** FireSim lights a disc with a radius of 0.75 of a cell. With 30 m cells a match starts as a disc 45 m wide. This was there before and is not changed.
