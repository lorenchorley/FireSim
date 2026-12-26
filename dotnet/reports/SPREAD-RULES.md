# Start of fires, two corrections and the distance on slopes

Four parameters of the C# fire spread, all **off** by default. Off, the engine gives the recorded results of the TypeScript, bit for bit.

| Parameter (`Fs.Solver/Fire/Spread/Params.cs`) | What it does | Recommendation |
|---|---|---|
| `Build.ByWidthAndFuel` | Slow start by the width of what was lit and by the fuel (D44) | **Off.** Condition 1 is not met |
| `NoFireWindWhereNoSpread` | A cell that cannot burn now has no share of fire-made wind | **On** |
| `KeepFarDistances` | A checkpoint keeps every distance that an ignition set | **On** |
| `RatesAlongGround` | The rates hold along the ground, the front moves on the map | **Off.** The sources do not settle it |

Set them with `SimulationOptions.Spread`. The studies behind the figures are in `Fs.Solver.Tests/Studies`; they run when `FS_STUDY_OUT` names a folder.

## 1. Slow start of fires (D44)

| Condition of the contract, section 8 | Result |
|---|---|
| 1. The six open tests pass with longer windows, or their cause is found. If one still fails, the rule is not used | **Not met.** Five pass. One fails: wind along the diagonal of the grid |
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

The likely cause is the grid and not the rule: the difference is there with no slow start at all, and the old rule passes only with this window and this cell size. The head distance differs by at most 2 % after 90 minutes in every run. But the condition says that the rule is not used if one test still fails, and it does. The long test stays in `StartWindowTests`, set aside with its reason. The mark was not moved.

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
| Lines, 10 m | no slow start at all | 34.2 % | +23.4 % | 60.8 % | missed |
| Lines, 30 m | none (today) | 66.9 % | -68.0 % | 3.3 % | missed |
| Lines, 30 m | `ByWidthAndFuel` | 23.6 % | +7.0 % | 77.5 % | **met** |
| Lines, 30 m | `NoFireWindWhereNoSpread` | 66.9 % | -68.0 % | 3.3 % | missed |
| Lines, 30 m | `KeepFarDistances` | 66.9 % | -68.0 % | 3.3 % | missed |
| Lines, 30 m | `RatesAlongGround` | 66.9 % | -68.0 % | 3.3 % | missed |
| Points, 10 m | none (today) | 44.4 % | -49.1 % | 45.8 % | missed |
| Points, 10 m | `ByWidthAndFuel` | 40.7 % | -20.8 % | 37.5 % | missed |
| Points, 10 m | no slow start at all | 243.0 % | +206.6 % | 0 % | missed |
| Points, 30 m | none (today) | 45.7 % | -50.3 % | 25.0 % | missed |
| Points, 30 m | `ByWidthAndFuel` | 35.7 % | -24.1 % | 50.0 % | missed |

The runs are on flat ground and every cell can burn, so the last three parameters cannot change them. This table does not judge them.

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
