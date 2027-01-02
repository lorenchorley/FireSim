# The application against the reference simulation

Two cases. `grass-flat`: flat ground, cured grass at 8 % moisture, wind about 4 m/s, a first burning circle of 60 m radius, 4 minutes. `heath-calm`: flat ground, heath, wind about 2 m/s, the same circle, 6 minutes. Preliminary: the reference has run its levels 1 and 2 only, level 3 is not done. The rule for the verdict was written before the first comparison ([DESIGN.md](DESIGN.md), section 10): a difference counts only when it is more than three times the change between the levels of the reference.

**For the owner**
1. With small map cells (10 m) and the slow start off, the application puts the fire in the right place: burnt area and distance of the head agree with the reference within what the reference can tell (1.4 % and 0.7 % apart). The arrival times differ by 5 % on average, which is a little more than that.
2. With its normal cells of 30 m a small fire is 4 % too small, but what a user draws is lit too large: a circle of 60 m radius starts with 82.5 m and burns 39 % too much after 4 minutes with the slow start off, 22 % too much with today's slow start.
3. In a weak wind the application draws in air too strongly towards the fire, about 1.4 to 2.4 times too strongly 300 to 400 m away. This does not move the fire itself, but it matters for smoke, embers and a second fire nearby.

## Correction of 26 December: areas and widths of the first version were wrong

The first version read many sizes too small, in the application and in the reference. That was a fault of this comparison, not of the application. Heads and winds did not change.
- **Cause 1.** The size is read from the arrival times of the cells on both sides of the front. Where the outer cell had not burnt when the run ended, the front was put at the last burnt cell. Slow flanks and backs lost up to one cell, most of all with 30 m cells. Now every run goes on until these cells have burnt, and says "whole".
- **Cause 2.** From level 2 on, a few places in the reference burnt while the front was made new and never got a time (2 of them in each case). Now they get one; the files of the runs were repaired from the cells around them, with a mean error of 0.01 s in grass and 0.05 s in heath, and at most 0.4 s and 1.1 s.
- **Check.** The size read now agrees with the area that the reference calculates from its own front: 3.775 against 3.787 ha, and 2.331 against 2.335 ha.

| After 4 minutes in grass, tier standard | First version | Now |
|---|---|---|
| Reference, level 1 / 2 | 3.710 / 3.665 ha | 3.797 / 3.775 ha |
| Limit for the area | 0.135 ha | 0.066 ha |
| Slow start off, 10 m cells | 3.678 ha (+0.4 %) | 3.722 ha (-1.4 %) |
| Corrected slow start, 10 m | 3.503 ha (-4 %) | 3.548 ha (-6 %) |
| Today's slow start, 10 m | 2.985 ha (-19 %) | 3.031 ha (-20 %) |
| Slow start off, 30 m | 3.413 ha (-7 %), width 162.1 m | 3.611 ha (-4 %), width 166.0 m |
| Circle as drawn, 30 m: off / corrected / today's | 4.896 / 4.692 / 4.257 ha (+34 / +28 / +16 %) | 5.244 / 5.040 / 4.608 ha (+39 / +34 / +22 %) |
| The two slow starts against none, 10 m | -4 % and -19 % | -5 % and -19 % |

In brackets: against level 2 of the reference. The verdicts "more than the limit" or "not decided" stay the same for these areas. Two others change: the width with 30 m cells was "not decided" and is now 4.4 m too large; the area of `fast` with 10 m cells was "not decided" and is now 1.9 % too small, just over the limit.

## Grass: the numbers at 4 minutes

Tier standard. The circle is given so that it really is 60 m. **Bold** = more than the limit, so it says something about the application. Plain = not decided.

| Quantity | Reference, level 1 / 2 | Limit (3 × change) | Slow start off, 10 m cells | Corrected slow start, 10 m | Today's slow start, 10 m | Slow start off, 30 m cells |
|---|---|---|---|---|---|---|
| Burnt area (ha) | 3.797 / 3.775 | 0.066 | 3.722 | **3.548** | **3.031** | **3.611** |
| Head, from the middle (m) | 217.9 / 216.9 | 3.0 | 215.3 | **204.8** | **172.5** | **210.0** |
| Width (m) | 162.1 / 161.6 | 1.5 | **163.9** | 163.0 | **159.8** | **166.0** |
| Arrival, mean difference | 0.84 s (0.8 %) | 2.5 s (2.4 %) | **4.8 s (4.9 %)** | **11.2 s (12.4 %)** | **33.9 s (42.9 %)** | **14.9 s (18.7 %)** |
| Arrival, 90 % value | 2.4 s (2.1 %) | 7.2 s (6.3 %) | **9.5 s (11.0 %)** | **20.5 s (20.4 %)** | **62.3 s (59.1 %)** | **23.2 s (42.3 %)** |
| Fire's wind, strongest (m/s) | 1.73 / 2.04 | 0.94 | 1.17 | 1.13 | **1.01** | **1.03** |
| idem, 400 m against the wind | 0.029 / 0.032 | 0.009 | 0.027 | 0.025 | **0.021** | 0.024 |
| idem, 400 m to the side | 0.033 / 0.035 | 0.006 | **0.042** | 0.040 | 0.033 | **0.042** |
| idem, 400 m down the wind | -0.749 / -0.725 | 0.07 | **-0.48** | **-0.45** | **-0.36** | **-0.39** |

The fire's wind is the part towards the fire; a minus sign is away from it. The application takes a part of it out at the head of the fire, so its strongest value may be higher than shown.

**What stands behind it**
- **What level 3 can change.** In a run of one minute the arrival times changed more from level 2 to 3 (0.91 s) than from 1 to 2 (0.37 s). So the limits for the arrival times here are probably too small, and the verdict on the 4.8 s and 9.5 s with the slow start off may become "not decided". The large differences (today's slow start, cells of 30 m) are far above that.
- **Wind.** In the reference the wind without fire falls from 3.87 m/s (1 minute) to 3.77 m/s (4 minutes) by the drag of the ground. The application holds its wind. The table gives it the mean of the reference, 3.83 m/s; this was decided after the first comparison, which gave it 4 m/s. With 4 m/s and 10 m cells the area with the slow start off is 3.849 ha, 2.0 % above the reference and just over the limit, and the head is 5.6 m too far.
- **Tiers.** `high` gives the same verdicts as `standard` with the slow start off and 10 m cells (3.747 ha), except to the side of the fire (0.036 m/s, not decided). `fast` has no 3-D air model: 400 m from the fire its wind is 0.13 to 0.18 m/s towards the fire on all sides, down the wind with the wrong sign, and its strongest value is 0.58 m/s. Its area is 3.703 ha, 1.9 % below the reference and just over the limit.
- **Where the difference in arrival comes from.** Without any fire wind, against the front of the reference alone in the same steady wind, the application is already 3.7 s off with 10 m cells and 13.3 s with 30 m cells. So most of it is how the front moves over the map, not the air.
- **The fire's wind hardly matters here.** The front of the reference alone, in its mean wind, gives 3.740 ha and a head at 216.7 m; the full reference 3.775 ha and 216.9 m.
- **Cells of 30 m** are half the radius of this circle. The reading of the size is tested to 2 % of the size, so smaller differences at 30 m are not judged.
- **Shared, so not checked here:** the published spread formulas, the fuel tables, the heat of the fuel and the rule how the head feels the wind. **Independent:** the movement of the front, the air, the turbulence, the drag of the ground, and how heat and wind are exchanged.

## The margin around a drawn fire

The application adds 0.75 fire cells around an area that is lit (`IgnitionRadiusCells`). The same circle of 60 m radius, drawn as a user draws it, tier standard, slow start off, 4 minutes (command `margin`; without = `LevelSet.IgnitionRadiusCells` set to 0):

| Fire cells | Radius at the start, with / without | Area with | Area without | Head with / without | Width with / without |
|---|---|---|---|---|---|
| 10 m | 67.5 / 60 m | 4.270 ha (+13 %) | 3.721 ha (-1 %) | 223.3 / 215.3 m | 178.3 / 163.9 m |
| 20 m | 75 / 60 m | 4.795 ha (+27 %) | 3.654 ha (-3 %) | 229.2 / 213.1 m | 194.9 / 164.0 m |
| 30 m | 82.5 / 60 m | 5.244 ha (+39 %) | 3.610 ha (-4 %) | 234.8 / 210.0 m | 213.4 / 166.0 m |
| Reference | 60 m | | 3.775 ha | 216.9 m | 161.6 m |

In brackets: against the reference, level 2. Without the margin the area changes by 3 % between cells of 10 and 30 m; with it, by 23 %, and all sizes are too large. The margin is a fixed width, so its share falls for a larger fire.

## Heath in a weak wind: is the wind that the fire makes right enough?

The marks W1 to W3 were written before the first run ([DESIGN.md](DESIGN.md), section 11). Mean wind of minutes 3 to 6 at 10 m, the part towards the fire (m/s). 10 m fire cells, slow start off. **Bold** = more than the limit.

| Place | Reference, level 1 / 2 | Limit | fast | standard | high |
|---|---|---|---|---|---|
| 300 m, all sides (W1) | 0.106 / 0.186 | 0.240 | 0.415 | 0.379 | 0.282 |
| 400 m, all sides (W1) | 0.154 / 0.192 | 0.114 | **0.311** | **0.377** | 0.282 |
| 300 m, against the wind | 0.190 / 0.186 | 0.012 | **0.393** | **0.419** | **0.301** |
| 300 m, to the side | 0.180 / 0.182 | 0.006 | **0.411** | **0.442** | **0.328** |
| 300 m, down the wind | 0.092 / 0.915 | 2.5 | 0.450 | 0.636 | 0.339 |
| 400 m, against the wind | 0.116 / 0.136 | 0.060 | **0.298** | **0.242** | 0.194 |
| 400 m, to the side | 0.152 / 0.150 | 0.006 | **0.310** | **0.316** | **0.249** |
| 400 m, down the wind | 0.648 / 0.985 | 1.0 | 0.330 | 1.364 | 0.883 |

- **W1, strength on all sides within one third: missed by `fast` (+62 %) and `standard` (+96 %) at 400 m.** `high` is 47 % too strong there, but that is not decided. At 300 m nothing is decided.
- **W2, direction: met by all tiers** against the wind and to the side. Down the wind the reference itself is not settled, because the plume moves over the place where it is read, so the wrong sign of `fast` in grass has no second proof here.
- **W3, effect on the spread: met by all tiers**, but it is a weak proof. The wind of the fire changes the area at 6 minutes by -0.1 % in the reference and by 0.0 % (`fast`), -0.3 % (`standard`) and -0.7 % (`high`) in the application, and the head by less than half a metre. Both programs take the fire's own wind out at the head by the same rule, because the spread formulas already contain it. So this case cannot say whether that rule is right.

| At 6 minutes | Reference, level 1 / 2 | Limit | fast, 10 m | standard, 10 m | high, 10 m | standard, 30 m |
|---|---|---|---|---|---|---|
| Burnt area (ha) | 2.356 / 2.331 | 0.075 | 2.303 | 2.297 | 2.288 | **2.222** |
| Head, from the middle (m) | 127.2 / 126.9 | 0.9 | 126.6 | 126.2 | 126.1 | **123.6** |
| Width (m) | 143.8 / 143.6 | 0.6 | **146.0** | **142.0** | **142.3** | **141.6** |
| Arrival, mean difference | 5.6 s (3.6 %) | 16.8 s | 10.9 s | 13.7 s | 16.3 s | **24.7 s** |

**Is it the comparison and not the application?** Looked at and not the reason: the heat that goes into the air (mean of the values at minutes 3 to 6: 1160 MW in the reference, 1180 MW in `standard`), the height at which the wind is read (50 m in both), and the step from 50 to 10 m (0.80 in the application, 0.74 in the reference: 8 %). The reference changes by 2 % against the wind and to the side at 300 m when its air cells at the fire go from 100 to 50 m. The strongest updraught of the application is weaker (6 to 8 m/s against 9 to 18 m/s in minutes 3 to 6), so its plume is broader and slower while more air flows in near the ground. The cause is in the next section.

**The heat comes in pulses with large cells.** With 30 m fire cells the heat into the air jumps between 91 and 1865 MW from minute to minute in `standard` (39 and 1851 MW in `fast`), because whole rows of cells light at once in a slow fire; with 10 m cells between 658 and 1692 MW, in the reference between 1033 and 1257 MW (minutes 2 to 7). The mean over some minutes is near that of the reference. The smoke and the plume will show these pulses.

Made by `run grass-flat --minutes 4.5 --level 1` and `2` and `run heath-calm --level 1` and `2`, all with `--folder FOLDER`, then `compare FOLDER 2 same`, `compare FOLDER 2 own`, `margin` and `calm FOLDER 2`.

## Why the application draws in too much air

One change at a time in a copy of the source ([DESIGN.md](DESIGN.md), section 12: marks written before the runs). Wind towards the fire (m/s) in the two places of the marks. The reference has 0.192 and 0.182. Excess of `standard`: 0.185 and 0.260.

| Change in `standard` | 400 m, all sides | 300 m, to the side | Share of the excess taken away | Mark S1 |
|---|---|---|---|---|
| As it is (air cells 133 m, step 12 s) | 0.377 | 0.442 | | |
| **Air cells 67 m** | 0.219 | 0.217 | 85 %, 87 % | **cause** |
| **Air cells 50 m** | 0.210 | 0.193 | 90 %, 96 % | **cause** |
| Air cells 100 m | 0.285 | 0.332 | 50 %, 42 % | contributes |
| Step at most 3 s | 0.249 | 0.332 | 69 %, 42 % | contributes |
| Step 3 s, limits of the mixing as with 12 s | 0.470 | 0.521 | more air | not the cause |
| Limit of the mixing 0.2 instead of 0.1 | 0.231 | 0.304 | 79 %, 53 % | cause, not settled |
| Limit across 0.25 | 0.199 | 0.266 | 96 %, 68 % | cause, not settled |
| No limit across | 0.165 | 0.206 | 115 %, 91 % | cause, not settled |
| No limit up | 0.368 | 0.435 | 5 %, 3 % | not the cause |
| Limit 0.05 | 0.497 | 0.534 | more air | |
| Mixing constant 0.18 / 0.10 / 0.35 | 0.334 / 0.427 / 0.442 | 0.357 / 0.419 / 0.569 | 23 %, 33 % / more / more | contributes / not / not |
| No mixing | 0.716 | 0.908 | more air | |
| Heat mixed as fast as momentum | 0.341 | 0.389 | 19 %, 20 % | contributes, just |
| Mixing length of the reference | 0.568 | 0.558 | more air | |
| Heat depth 30 / 100 / 200 m | 0.415 / 0.322 / 0.267 | 0.470 / 0.397 / 0.344 | more / 30 %, 17 % / 59 %, 38 % | not / contributes / contributes |
| Lowest level 15 / 60 m | 0.351 / 0.281 | 0.395 / 0.389 | 14 %, 18 % / 52 %, 20 % | not / contributes |
| Site 4.8 km (the fire lies between cells, not in one) | 0.346 | 0.482 | 17 % / more | not the cause |
| Limit of the heating 1000 K | 0.402 | 0.472 | more air | not the cause |
| No drag, drag twice, pressure 1e-6 or one round, no strip, no pull to the wind without fire, top 5 km, site 9.2 km | 0.375 to 0.380 | 0.441 to 0.444 | under 2 % | not the cause |

The wind without a fire was 1.948 m/s in every row. The burnt area at 6 minutes stayed between 1.97 and 2.32 ha; below 2.23 only without mixing, with the constant 0.10 and with the length of the reference at 133 m.

**The cause: the air cells of 133 m are too large for a fire 120 to 140 m wide.** The whole plume stands on about one cell. Then the numbers decide how much the plume mixes, and so how much air it draws in.
- The proof does not need the settings of the application: with *the same mixing length as the reference and no limits*, the inflow at 400 m is 0.530 at 133 m, 0.272 at 100 m, 0.174 at 67 m and 0.170 at 50 m, against 0.192 in the reference. To the side at 300 m: 0.517, 0.310, 0.187, 0.166 against 0.182.
- With small cells the plume is also stronger, as in the reference (strongest wind up 7.7 m/s at 67 m, 9.1 at 50 m, against 6.7).
- **The long step adds to it.** The mixing may not pass 0.1 cell²/step. The rule is from WRF, whose guide asks for steps of at most 6 s per km of cell, 0.8 s here. The application makes steps of 12 s, so the limit is 15 times tighter and cuts the mixing of heat in 35 % of the cells of the plume.
- **Lifting that limit alone is no repair.** It gives the right inflow at 133 m by luck: with a step of 3 s the result moves by 46 % (0.166 to 0.243; mark S5 missed), and the plume gets slower, 3.1 m/s instead of 6.7, so the smoke would stay too low.
- 67 m is not settled to 10 % either, the mark of the fourth round. As it is, 50 m moves it by -4 % and -11 %, a step of 3 s by -16 % and -3 %; with the mixing length of the reference by -2 % and -11 %, and by +12 % and +21 %. All eight values stay within one third of the reference (W1).
- In the reference at level 1 the mixing constant (0.10, 0.25), the wall length, the drag and the heat depth leave the inflow at 400 m between 0.114 and 0.168 (0.154 as it is). None of them explains a factor of two there either.

**`fast`** has no plume. Its inflow is the constant `PyroK` times the heat: half the constant gives half the wind (0.156), twice gives twice (0.623). A larger site changes nothing, a shorter smoothing 5 %. Hilton et al. (MODSIM 2017), who published the method, vary their constant from 10 to 200 and write that the values are "not currently related to physical parameters". The later paper (2018) could not be read. So there is no published value that would correct it, and a value taken from this comparison would be a fit.

**Proposal.** Air cells down to 67 m in `high` (`NTier` 60 to 90, and the smallest cell 100 to 66 m for this tier only: the limit is shared, and `standard` would otherwise change too on sites below 4.5 km), not in `standard`.

| On this site, 6 km | 400 m, all sides | 300 m, all sides / to the side | Strongest wind up | Area, head at 6 min | Time of 3 runs, 4 threads |
|---|---|---|---|---|---|
| Reference, level 2 | 0.192 | 0.186 / 0.182 | 9 to 18 | 2.331 ha, 126.9 m | |
| `high` today (100 m) | 0.282 | 0.282 / 0.328 | 6.6 | 2.288 ha, 126.1 m | 35 s |
| `high` with 67 m | 0.218 | 0.237 / 0.215 | 7.6 | 2.282 ha, 125.9 m | 58 s |
| `standard` today (133 m) | 0.377 | 0.380 / 0.442 | 6.7 | 2.297 ha, 126.2 m | 28 s |
| `standard` with 67 m | 0.219 | 0.233 / 0.217 | 7.7 | 2.290 ha, 126.0 m | 46 s |

- It meets W1, W2, W3 and S3. `high` takes 1.7 times as long and its air 2.25 times the memory.
- The form, smaller cells until the result no longer moves, is the usual proof of a grid (Roache 1994, J. Fluids Eng. 116, 405-413; known, not read again for this). **For the number 67 m there is no published source.** It comes from the application's own runs at 133, 100, 67 and 50 m; the reference confirms it. By mark S4 this makes it an option to decide on, not a correction to apply.
- It works only on small sites. The cell is the side of the site over `NTier`: at 12 km it would be 133 m again. A fine air box that follows the fire would hold everywhere, as the nested boxes of WRF and of the reference do, but that is a new part of the program.
- It moves everything that `high` gives in the air: plume height, smoke, embers, the stored numbers of its tests. Only this one fire was tried.
- **Doing nothing is also sound for the spread:** the place of the fire does not depend on it here (area within 1 %, head within 0.3 m). It matters for smoke, embers and a second fire close by.

Made by `Fs.Reference.Cli/Study/air.sh make` and `run NAME TIER SIDE CONSTANT=value ...`, and by `inflow-reference NAME ...`.

## What the pulses of heat do to the smoke and the wind

Heath in a weak wind, `standard`, 12 minutes ([DESIGN.md](DESIGN.md), section 13: marks written before the runs). "Even" lets the heat of a cell start evenly over the time that the front needs to cross it. The truth is taken as 10 m cells with even heat. Mean distance from it at the ten minutes 3 to 12:

| | 30 m, today | 30 m, even | 10 m, today |
|---|---|---|---|
| Heat into the air at the minute | 57 % (91 to 3694 MW) | 18 % (577 to 1336 MW) | 24 % (794 to 1692 MW) |
| Height below which 95 % of the smoke is | 4.5 % | 2.0 % | 3.6 % |
| Mean height of the smoke | 7.0 % (at most 19 %) | 2.0 % | 5.2 % |
| Amount of smoke in the air | 7 % | **15 %, always too little** | 10 % |
| Wind of the fire to the side at 400 m | **18 % (at most 48 %)** | **19 %, always too weak** | 9 % |
| Burnt area at 12 minutes (ha; truth 3.839) | 3.816 | 3.825 | 3.851 |

- **H1: the pulses do not matter for the height of the smoke** (under 10 %). The air evens them out: the smoke of one minute joins that of the ten before. **They matter for the wind of the fire** (18 %).
- **H2: met only for the height of the smoke, missed for the wind.** The even heat is smooth but comes half a crossing too late, 80 s at the head and some minutes at the flanks. A growing fire then always gives too little heat, smoke and wind. The truth has the same fault, about a third as large.
- So the option should not be built in this form. The heat has to start when the front *enters* the cell, not when it is at the middle. WRF-SFIRE does this: it takes the burnt share of each cell from the level set (Mandel et al. 2011, Geosci. Model Dev. 4, 591-610; known, not read again for this). The front of the application is a level set too. That form was not tried.
- Smaller fire cells are the remedy that exists today.

Made by `Fs.Reference.Cli/Study/air.sh pulses NAME standard CELL [Evenly=1]`.
