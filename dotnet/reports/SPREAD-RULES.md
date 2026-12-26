# Start of fires, their size, the shape of the front, two corrections and the distance on slopes

Seven parameters of the C# fire spread, all **off** by default. Off, the engine gives the recorded results of the TypeScript, bit for bit.

| Parameter (`Fs.Solver/Fire/Spread/Params.cs`) | What it does | Recommendation |
|---|---|---|
| `LevelSet.SecondOrder` | The front moves correctly in every direction of the grid (section 6) | **On**, with the next one |
| `Junction.OnlyClosing` | One fire alone is no longer taken for two fires that meet (section 6) | **On** |
| `Build.ByWidthAndFuel` | Slow start by the width of what was lit and by the fuel (D44) | **On, only together with the two above and the one below.** Alone, condition 1 is not met and small drawn fires get worse |
| `LevelSet.AreaAsDrawn` | A drawn area starts with the size drawn (section 7) | **On, together with `ByWidthAndFuel`** |
| `NoFireWindWhereNoSpread` | A cell that cannot burn now has no share of fire-made wind | **On** |
| `KeepFarDistances` | A checkpoint keeps every distance that an ignition set | **On** |
| `RatesAlongGround` | The rates hold along the ground, the front moves on the map | **Off.** The sources do not settle it |

Set them with `SimulationOptions.Spread`. The studies behind the figures are in `Fs.Solver.Tests/Studies`; they run when `FS_STUDY_OUT` names a folder.

## 1. Slow start of fires (D44)

| Condition of the contract, section 8 | Result |
|---|---|
| 1. The six open tests pass with longer windows, or their cause is found. If one still fails, the rule is not used | **Met with the two corrections of the front** (section 6). Without them one test fails: wind along the diagonal of the grid. Its cause is found, and it is not the rule |
| 2. The cells on the flanks that burn up to 6 % too early are explained | Met for the flanks, by comparison with a control. One case behind the fire is not explained |
| 3. P-rotation passes, the checkpoint stays within its limit | Met. Seeds 101 to 108; same limit as without the rule |
| 4. The C# runs give the figures of the study | Met. All 144 fires, largest difference 0.0004 m/s |
| 5. The slower start in damp or light forest is not presented as certain | Confirmed, see below. The words are not on the screens |

**Condition 1.** The test compares the burnt cells with the wind along the grid and along its diagonal. The mark is 5 %.

| Run | Old rule | New rule | No slow start |
|---|---|---|---|
| Window of the TypeScript test, 90 minutes | 3.3 % | **5.6 %** | 9.7 % |
| 3 hours | **11.4 %** | **9.1 %** | 11.5 % |
| 90 minutes, 20 m cells | 6.6 % | 4.6 % | 10.5 % |
| 90 minutes, 15 m cells | 10.2 % | 9.9 % | 10.3 % |

The cause is in the solver of the front and not in the rule (section 6). It is there with the old rule, with the new rule and with no slow start. With the corrections, the test of 3 hours passes with both rules, with the same mark: `Step_DiagonalForThreeHoursWithFrontCorrections_AgreesWithTheGridAxis`. The test without them stays in `StartWindowTests`, set aside with its reason. The mark was not moved.

**Why 5.6 % with the new rule and 3.3 % with the old one.** By chance. The ignition was moved to 25 places inside its cell, a few metres each time. The result of the test then goes from -7 to +9 % with the old rule, and from -5 to +11 % with the new one. The mean is +0.8 % and +1.3 %, with a spread of about 4 % (standard deviation). 4 of the 25 places fail with the old rule, 6 with the new one. The new rule adds no error of its own that these runs can show.

The rewind test needs a spot fire. With seed 5, used by the TypeScript, none started within the longer window, with either rule. The test now takes the first seed from 5 to 16 that has one. It passes with both rules. P-moreWind passes on 6 km of flat ground.

**Condition 2.** Same fires with and without a slow start, whole runs, 30 m cells. "Too early" is the largest share of the arrival time, on the flanks.

| Fire | New rule | New rule, shape held constant | No slow start, shorter time step (control) |
|---|---|---|---|
| Grass, 30 km/h, point / 50 m / 200 m | 42 / 5.3 / 7.7 % | 0 / 0 / 0.3 % | 8.9 / 2.8 / 4.2 % |
| Forest, 15 km/h | 0 / 0.1 / 0.3 % | 0 / 0 / 0 % | 2.0 / 0.5 / 1.9 % |
| Forest, 40 km/h | 37 / 2.1 / 9.6 % | 0 / 1.0 / 1.1 % | 5.7 / 4.9 / 12.3 % |
| Heath, 25 km/h | 0 / 1.6 / 2.1 % | 0 / 0 / 0 % | 7.6 / 3.9 / 6.1 % |

Nearly all of it comes from the rounder shape of a young fire: a rounder fire is wider, so its flanks arrive sooner. What stays is at most 1.1 % in these runs, and 5.2 % (15 s) with a fixed wind and a time step of 3 s. The study found 6 %; its own cases were not run again. A shorter time step alone, with no slow start, moves the flanks by up to 12 %. With a constant shape the rule multiplies every speed of a cell by the same number, so it cannot favour the flanks by itself. This points to the numerical method, and not to the rule.

Not explained: forest at 15 km/h, a line of 200 m, 15 m cells, constant shape. Behind the fire, cells burn up to 12 % (84 s) too early. The control does not show this.

**Condition 5.** Share of full speed of a point fire in forest, wind 5 km/h:

| Forest | 10 min, old / new | 30 min | 60 min |
|---|---|---|---|
| Damp (10 %, 15 t/ha) | 68 / 31 % | 97 / 67 % | 100 / 89 % |
| Dry and light (6 %, 10 t/ha) | 68 / 41 % | 97 / 79 % | 100 / 96 % |
| Dry and heavy (6 %, 15 t/ha) | 68 / 65 % | 97 / 96 % | 100 / 100 % |

With 25 km/h of wind or more the new rule starts faster than the old one everywhere in this table.

## 2. The CSIRO grass fires

120 fires lit as lines, 24 lit at a point. Marks set before: typical error at most 30 %, bias within 20 %, at least 68 % of the fires within 35 %.

| Fires, cells | Parameter on | Typical error | Bias | Within 35 % | Marks |
|---|---|---|---|---|---|
| Lines, 10 m | none (today) | 67.2 % | -68.4 % | 3.3 % | missed |
| Lines, 10 m | `ByWidthAndFuel` | 24.1 % | +7.9 % | 75.8 % | **met** |
| Lines, 10 m | both corrections of the front | 69.3 % | -70.4 % | 3.3 % | missed |
| Lines, 10 m | `ByWidthAndFuel` and both corrections | 23.0 % | +4.3 % | 78.3 % | **met** |
| Lines, 10 m | no slow start at all | 34.2 % | +23.4 % | 60.8 % | missed |
| Lines, 30 m | none (today) | 66.9 % | -68.0 % | 3.3 % | missed |
| Lines, 30 m | `ByWidthAndFuel` | 23.6 % | +7.0 % | 77.5 % | **met** |
| Lines, 30 m | both corrections of the front | 69.3 % | -70.4 % | 2.5 % | missed |
| Lines, 30 m | `ByWidthAndFuel` and both corrections | 22.1 % | +0.8 % | 80.0 % | **met** |
| Lines, 30 m | `NoFireWindWhereNoSpread` | 66.9 % | -68.0 % | 3.3 % | missed |
| Lines, 30 m | `KeepFarDistances` | 66.9 % | -68.0 % | 3.3 % | missed |
| Lines, 30 m | `RatesAlongGround` | 66.9 % | -68.0 % | 3.3 % | missed |
| Points, 10 m | none (today) | 44.4 % | -49.1 % | 45.8 % | missed |
| Points, 10 m | `ByWidthAndFuel` | 40.7 % | -20.8 % | 37.5 % | missed |
| Points, 10 m | both corrections of the front | 46.1 % | -50.8 % | 33.3 % | missed |
| Points, 10 m | `ByWidthAndFuel` and both corrections | 40.5 % | -22.3 % | 37.5 % | missed |
| Points, 10 m | no slow start at all | 243.0 % | +206.6 % | 0 % | missed |
| Points, 30 m | none (today) | 45.7 % | -50.3 % | 25.0 % | missed |
| Points, 30 m | both corrections of the front | 45.2 % | -50.0 % | 29.2 % | missed |
| Points, 30 m | `ByWidthAndFuel` | 35.7 % | -24.1 % | 50.0 % | missed |
| Points, 30 m | `ByWidthAndFuel` and both corrections | 34.4 % | -24.6 % | 50.0 % | missed |

The runs are on flat ground and every cell can burn, so `NoFireWindWhereNoSpread`, `KeepFarDistances` and `RatesAlongGround` cannot change them. This table does not judge them. `OnlyClosing` alone gives the same figures as today (lines at 30 m, points at 10 m).

**What is left in the point fires.** The error is in the 9 fires that were watched for less than 2 minutes: the model gives 0.22 to 0.50 of their speed. The 15 others give 28.9 %, +5.1 % and 60 % within 35 %.

**Do the measurements allow better?** Not clearly. Three fires with the same inputs ran at 0.64, 0.48 and 0.55 m/s. One constant speed for all 24 gives 35.1 %, and a line fitted on the wind 32.1 % (each fire left out in turn), so even a fit misses the mark of 30 %. Nothing was tuned on these 24 fires.

## 3. The recorded scenarios

The same whole run with a parameter off and on. "Middle difference" is that of the arrival times of the cells burnt in both; a minus sign means earlier.

| Scenario | Parameter on | Burnt area | Spot fires | Cells burnt in only one of the two runs | Middle difference |
|---|---|---|---|---|---|
| Katoomba 3 km, fast, no embers | none | 27.9 ha | 0 | | |
| | `ByWidthAndFuel` | 30.9 ha (+11 %) | 0 | 33 of about 330 | -89 s |
| | `RatesAlongGround` | 27.0 ha (-3 %) | 0 | 12 | +6 s |
| Katoomba 3 km, fast | none | 34.3 ha | 6 | | |
| | `ByWidthAndFuel` | 31.1 ha (-9 %) | 1 | 91 | -60 s |
| | `RatesAlongGround` | 28.7 ha (-16 %) | 1 | 108 | +17 s |
| Katoomba 3 km, standard | none | 38.8 ha | 1 | | |
| | `ByWidthAndFuel` | 45.2 ha (+16 %) | 3 | 127 | -90 s |
| | `RatesAlongGround` | 41.6 ha (+7 %) | 4 | 129 | +7 s |
| Katoomba 6 km, 4 hours | none | 1,495 ha | 22 | | |
| | `ByWidthAndFuel` | 1,658 ha (+11 %) | 23 | 3,013 of about 17,500 | -345 s |
| | `RatesAlongGround` | 1,436 ha (-4 %) | 17 | 5,661 | -430 s |
| Warrumbungles 6 km, 4 hours | none | 2,871 ha | 3 | | |
| | `ByWidthAndFuel` | 2,870 ha (0 %) | 1 | 94 | -11 s |
| | `RatesAlongGround` | 2,841 ha (-1 %) | 2 | 345 | +119 s |

- `NoFireWindWhereNoSpread` and `KeepFarDistances` leave the last picture of all five runs the same, bit for bit.
- With embers, any change of the fire changes which embers start a spot fire. One run then says little about a parameter: only the first scenario has no such chance in it.
- Going back to 15 minutes and running again gives the same last picture in all 25 runs, but for the list of insights. That list also differs with every parameter off. The reason was not looked for.

## 4. The two faults

**The wind of another cell.** For a cell that cannot burn, the model kept the share of fire-made wind of the cell that it had calculated before. The only reader is the list of factors of a cell (`FactorsAt`). The spread does not use it. The correction sets it to 0.

**The distances after an ignition.** The model keeps distances up to 8 cells from the front, an ignition sets them up to 9, and a checkpoint holds only the first. After going back in time, the cells between the two get the greatest distance. In the test the fire is the same afterwards, with and without the correction (one hour after). The correction makes the restored state equal to the saved one.

Both corrections: **on**, once the comparison with the TypeScript is no longer needed. They change nothing in the fires that were run, so a difference would be a new fault.

## 5. The distance on slopes

**The question.** A rate of spread says how many metres of ground a fire covers in an hour. The model uses it as metres on the map. On a slope the map distance is shorter: ground distance times the cosine of the slope.

**Its size.** Straight up or down the slope the fire is too fast on the map by 1.5 % at 10 degrees, 6 % at 20, 15 % at 30 and 41 % at 45. Across the slope there is no difference. `Step_RatesAlongGround_SlowsTheClimbByTheCosineOfTheSlope` measures it at 10, 20 and 30 degrees.

**What the sources say.**

- The TypeScript specification chose the map on purpose and marked it as unverified (`docs/research/00-synthesis.md`, section 7.1 and list of doubts, item 15).
- No source was found that says how the distance was measured for the McArthur and Vesta slope rule. The CSIRO documents on fire down a slope could not be read. Our research note says that their rule is derived with equal distances along the slope.
- The documentation of the older FARSITE says that its rates are along the ground and converts them to the map. WRF-Fire does not convert.

**Recommendation: off.** The likely answer is "along the ground", but it is not established for the rates that this app uses. Today's choice makes the fire faster on slopes, which is the safe side for training. The slope rule itself (twice the speed every 10 degrees) is less certain than this difference.

**Limits of the parameter.** It is exact when the head runs straight up, down or along the slope. In between it is approximate. The sideways spread on lee slopes is not converted.

## 6. The shape of the front

**The test.** One point fire on flat ground, wind of 25 km/h at 0, 15, 30 and 45 degrees to the grid, cells of 30, 15, 10 and 7.5 m. Every cell has the same speeds, so the exact front is known: the small ellipses of all the steps, added up. Study: `GridStudy`.

**Size of the cells alone is not the cause.** Error of the burnt area after 3 hours, no slow start:

| Cells | Today: 0 / 15 / 30 / 45 degrees | With both corrections |
|---|---|---|
| 30 m | +2.8 / +4.1 / +8.8 / +15.1 % | -2.0 / -1.8 / -1.1 / -0.6 % |
| 15 m | +1.1 / +2.1 / +12.3 / +26.2 % | -1.1 / -0.9 / -0.6 / -0.6 % |
| 10 m | +1.2 / +1.9 / +16.0 / +23.7 % | -0.8 / -1.0 / -0.6 / -0.5 % |
| 7.5 m | +1.6 / +4.3 / +14.9 / +22.1 % | -0.7 / -0.6 / -0.5 / -0.5 % |

Today the error at 30 and 45 degrees does not get smaller with smaller cells. The fire is up to 58 % too wide. The old and the new slow start give the same picture (at 7.5 m and 45 degrees: +20.6 and +21.6 %).

Ground burnt wrongly or missed, in percent of the exact area, 3 hours, largest of the four directions:

| Slow start | Today, 30 / 15 / 10 / 7.5 m | Corrected, 30 / 15 / 10 / 7.5 m |
|---|---|---|
| none | 18.6 / 28.5 / 25.2 / 23.5 | 2.3 / 1.1 / 1.0 / 0.7 |
| old rule | 15.0 / 25.1 / 23.4 / 21.9 | 3.3 / 2.0 / 1.3 / 1.1 |
| new rule | 14.6 / 22.4 / 24.4 / 22.9 | 3.3 / 1.9 / 1.4 / 1.1 |

With the corrections the error falls with the cells: order 0.8 to 1.0 with no slow start, 0.45 to 0.9 with the new rule.

**Cause 1: burnt cells do not follow the front.** Once a cell has burnt, its depth behind the front grows at the speed that the front had when it passed, whatever happens next. This was put into the TypeScript because the head of a narrow fire was too slow. On a flank it pushes the front outwards. Without this shortcut the flanks no longer run outwards, but the head is 10 to 18 % too slow (30 m). With slopes of second order as well, the head is right too. `LevelSet.SecondOrder` does both.

**Cause 2: one fire counted as two.** The app makes a fire faster where two fronts meet at a sharp angle. It compares only the directions of two pieces of front. The two sides of the tip of one narrow fire are also nearly opposite, so the tip got up to 1.97 times its speed. When the ignition is not in the middle of a row, the head was up to 21 % too far after 90 minutes. `Junction.OnlyClosing` also asks that the two pieces come closer to each other. Two fires that really meet keep their extra speed (tested). This rule works only when the air model does not move the wind towards the fire by itself, that is on the detail levels standard and high. On the level fast it is off, so `OnlyClosing` changes nothing there.

**Strong wind.** The same test with 40 km/h, wind along the grid and at 40 degrees to it, no slow start. Such fires are long and narrow. Errors of area / width / head:

| Fuel, cells, time | Wind | Today | Corrected |
|---|---|---|---|
| Forest, 30 m, 60 min | along | +17 / +16 / +14 % | -1 / +2 / -2 % |
| | 40 degrees | +29 / +40 / -7 % | 0 / +3 / -5 % |
| Forest, 15 m, 90 min | 40 degrees | **+58 / +100 / -4 %** | 0 / +1 / -2 % |
| Grass, 30 m, 30 min | along | +11 / +10 / +5 % | 0 / +1 / -2 % |
| | 40 degrees | +60 / +99 / -4 % | +1 / +2 / -3 % |
| Grass, 15 m, 30 min | 40 degrees | **+89 / +151 / -3 %** | +1 / +1 / -2 % |

Today's fire is far too wide there, and more so with smaller cells. With a slow start the picture is the same: +23 % today and -4 % corrected for grass after 30 minutes with the old one (30 m, 40 degrees). In the first 10 to 20 minutes the corrected head is up to 12 % behind, and today's up to 13 %.

**The head speed of the Warrumbungle fire.** At the end of the recorded run of 4 hours the head speed shown falls from 2.31 to 0.50 km/h with the corrections. This is not a slower fire and not a fault. The fire reaches the edge of its map of 6 km after 80 minutes, and at the end 72 to 80 % of all that can burn has burnt. The number shown is the fastest single cell of the last 15 minutes, and it jumps: 1.39 against 4.71 km/h at 220 minutes, the other way round. In the last 10 minutes both fires burn as many cells: 152 and 153.

What is real is the smaller area before the edge is reached: 423 against 623 ha after 60 minutes (-32 %). The wind there blows at 40 degrees to the grid with 38 km/h, the case of the table above. On flat ground the same two schemes differ by -18 % (forest, 60 minutes) and -22 % (grass, 30 minutes).

The same hills without embers, one first circle of 60 m, before the edge is reached (level fast):

| Fire cells | 30 min, today / corrected | 60 min | 90 min |
|---|---|---|---|
| 30 m | 42.7 / 32.7 ha | 206 / 167 ha | 651 / 423 ha (-35 %) |
| 20 m | 44.2 / 32.9 ha | 229 / 173 ha | 672 / 443 ha (-34 %) |

The corrected fire changes by 1 to 5 % with smaller cells, so it is not small because its cells are too large. These runs cannot say which of the two fires is right, because no exact fire is known on hills. The table on flat ground says it: there the corrected one is right. How much of the 35 % comes from the hills was not separated.

**What the corrections change elsewhere.**

- Young fires are a little too small instead of too large. After 30 minutes, 30 m cells, new rule: area -11 to -17 %, today +1 to +7 %. The ground burnt wrongly or missed is less: 7 to 14 %, today 11 to 21 %.
- The 131 other tests of the fire spread, run with the corrections on: 130 pass. One fails, `Step_WindTurnsNinetyDegrees_MakesTheFlankTheHead`: it looks at a point that burns today and not with the corrections. The exact front does not reach that point either (686 m, the point is at 705 m), so the test holds only because the flank is too wide today. It must be moved when the corrections become the default.
- With the new slow start as well, 128 of 131 pass. The three others are tests of the TypeScript with a window that is too short for that rule (section 1).

**Tried and not kept.** Second order alone, with the shortcut: 45 degrees +23.5 % at 15 m. A smaller limit in depth, no smoothing, half the time step, distances renewed more or less often: no real gain. Slopes taken from the side where the fire comes from: good with the shortcut (+4 % at 30 m), but +12 % at 15 m, and worse without it.

**A limit was needed.** A first version let the burnt cells beside a barrier get deeper as long as the fire waited there. When the barrier got fuel, the fire jumped. The limit of the TypeScript (3 cells) now holds there too. A limit of one cell stopped the sideways run on lee slopes.

## 7. The size of a fire when it is lit

**The fault.** The app makes everything that is lit larger by 0.75 cells on all sides: 22.5 m with cells of 30 m. A drawn circle of 60 m starts at 82.5 m, which is 1.9 times the area. Found by the reference simulation. The TypeScript has the same fault.

**The option.** With `AreaAsDrawn` an area starts with the size drawn, plus its own radius if it has one. An area that holds no cell centre is made larger only until it lights the nearest cell that can burn. Points and lines keep the margin: without it most of them would light no cell.

**The test.** Grass, flat, wind of 4 m/s, cells of 30 m, mean of 9 places inside a cell. The drawing is compared with the exact front of section 6 that starts from the drawing, with the speeds of the corrected slow start. That start is taken as right because it meets the marks on the measured line fires (section 2); this test does not prove it. Study: `DrawnFireStudy`. Error of the burnt area:

| Drawn | After | Today | Only `AreaAsDrawn` | Only `ByWidthAndFuel` | Both | Both, and the front corrected |
|---|---|---|---|---|---|---|
| Circle, radius 60 m | 4 min | +33 % | -12 % | **+45 %** | -2 % | -4 % |
| | 10 min | +18 % | -9 % | **+31 %** | +2 % | -2 % |
| | 30 min | +10 % | -3 % | **+17 %** | +3 % | -1 % |
| Circle, radius 150 m | 4 min | +22 % | -2 % | +23 % | -1 % | -1 % |
| Strip, 20 by 300 m | 4 min | +43 % | -7 % | +45 % | -6 % | -19 % |
| | 30 min | +13 % | 0 % | +15 % | +1 % | -6 % |
| Square, 10 m | 4 min | +1 % | -72 % | +143 % | +3 % | -25 % |
| | 30 min | -7 % | -19 % | +30 % | +11 % | -4 % |

- Today two errors hide each other: the margin makes a small fire too large, the slow start makes it too slow. Correcting only the slow start makes small drawn fires worse. Correcting only the size makes them too small. The two go on together.
- With cells of 10 m, both options and the corrected front, the circles are within 1 % of the exact area.
- **Limit.** An area narrower than a cell is too small at first with the corrected front: the grid cannot hold its shape. The error is still smaller than with the margin, but for the square of 10 m today, which is right at 4 minutes by chance.

**Points and lines have the same excess, and keep it.** Burnt area against a fire that starts from a true point or line, cells of 30 m, corrected slow start and front:

| Lit | At the start | 4 min | 10 min | 30 min |
|---|---|---|---|---|
| Line of 200 m | 22.5 m on each side | +37 %, 16 m too far ahead | +19 % | +9 % |
| Point | a disc of 22.5 m, 0.16 ha | 3.1 times (0.41 for 0.13 ha) | +49 % | +14 % |

The head of the point fire is right or a little behind (6 m behind after 10 minutes, 19 m after 30): the excess is in the width. For a real point fire of 0.13 ha one cell of 30 m (0.09 ha) is too coarse. Smaller cells are the cure, not a smaller margin.
