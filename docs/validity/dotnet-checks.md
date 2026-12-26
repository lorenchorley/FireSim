# The validity checks on the C# engine

The checks of [`README.md`](README.md) were written for the TypeScript engine. This page says which of them exist for the C# engine, and what they gave. It was first written before any check was carried over, so that nothing is done twice.

The marks are those of `src/sim/validation/passMarks.json` and of the TypeScript tests. **No mark is loosened to make a check pass.** A check that fails is listed here with its cause.

**Words.** *Same check*: the same setup and the same mark, in a whole run. *Part*: the same subject is tested on one part of the model, or in another setup; the whole run is still missing. *None*: nothing found.

## State on 2026-12-26, before the work

### Properties (`properties.test.ts`)

| Check | In C# | Where |
|---|---|---|
| Rotation | None | |
| More wind | Part: the third of its three tests, on a larger ground | `FireSpread/StartWindowTests` |
| More moisture | None | |
| Firebreak | None | |
| Later change | Part: one edit in the past, on one slope | `Sim/SimulationTests` |

### Stress cases (`fuzz.test.ts`)

| Check | In C# | Where |
|---|---|---|
| 40 fast and 4 standard cases, the long sweep of 560 | Part: the 560 cases run, but only the Head fire figure is judged | `Sim/HeadFireStopTests` |
| The checker reports each kind of fault | None | |

### Scenarios V1 to V22 (`slope`, `spread`, `mountain`, `coupling`, `spotting`, `thermal`, `system`)

| Scenario | In C# | Where |
|---|---|---|
| V1 up and down a slope | Part: planes of 20 and 30 degrees, other marks | `FireSpread/StartWindowTests` |
| V2 wind along the slope | None | |
| V3 wind across the slope | None | |
| V4 slowing at a crest | Part: the fire model alone | `FireSpread/ModelTests` |
| V5 backing at night | None | |
| V6 drainage wind at night | Part: another run of the same preset, both tiers | `Sim/ValidationTests`, `Atmosphere3D/AtmospherePhysicsTests` |
| V7 upslope wind by day | Part: the air alone, the litter alone | `Atmosphere3D/AtmospherePhysicsTests`, `Moisture/ModelTests` |
| V8 pattern of moisture | Part: made-up ground, not Katoomba | `Moisture/ModelTests` |
| V9 spotting distance | Part: the embers alone | `Embers/ValidationTests` |
| V10 sideways runs on a lee slope | Part: the fire model alone | `FireSpread/MountainTests` |
| V11 chimney | Part: the fire model alone | `FireSpread/MountainTests` |
| V12 wind change | Part: the turn of the flank in the fire model, the card | `FireSpread/ValidationTests`, `Fs.Explain.Tests/RulesTests` |
| V13 recent burn | Part: the fuel alone | `TerrainFuel/Ported/ValidationTests` |
| V14 junction | Part: the fire model alone, the card | `FireSpread/MountainTests`, `Fs.Explain.Tests/RulesTests` |
| V15 plume-dominated fire | None in a run | |
| V16 round and wind-driven fire | Same marks, longer runs | `FireSpread/StartWindowTests` |
| V17 coupling off | Part: the air alone | `Atmosphere3D/AtmosphereTests`, `AtmospherePhysicsTests` |
| V18 going back in time | Part: the first of three tests, in later hours; other rewinds | `FireSpread/StartWindowTests`, `Sim/SimulationTests` |
| V19 replay | Same subject, longer run | `Sim/ValidationTests`, `Fs.Scenario.Tests/Scenario/BuildTests` |
| V20 speed | Part: a time budget for each tier | `Sim/ValidationTests` |
| V21 wind scale | Part: the air alone | `Atmosphere3D/AtmospherePhysicsTests`, `AtmosphereTests` |
| V22 head with coupling | None | |
| Spotting over a ridge | Part: the embers alone | `Embers/MountainTests` |
| Fuel: break, burn scar, litter edit | None in a run | |

### Fixed scenarios, grid and tiers

| Check | In C# | Where |
|---|---|---|
| Six fixed scenarios (`golden/`) | None. Instead, eight recorded runs of the TypeScript are equal bit for bit | `Sim/WholeRunTests` |
| Smaller step, finer cells (`convergence.test.ts`) | None | |
| Fast, Standard and High (`studies/simulation-validity/tiers`) | None | |
| Browser check | Does not apply: the C# engine does not run in the page | |

## Results

The tests are in `dotnet/Fs.Solver.Tests/Validity`, category `Validity`; the long ones are also `WholeRunLong`. With `FS_VALIDITY_OUT` set to a file name, each test writes what it measured there. The figures of the TypeScript are those of `src/sim/validation/results/validity-run.json`, or of a run of its tests on 2026-12-26.

### Group 1: properties, stress cases, V2, V3, V5, V15, V22

Run on 2026-12-26 on commit e65abf55. All passed. Every figure of the properties and of the stress cases is the same as in the TypeScript, to the last digit.

| Check | Result in C# | TypeScript |
|---|---|---|
| Rotation, 24 pairs | the largest difference in an arrival time is 0.0017 s; 6 pairs equal bit for bit | idem |
| More wind | the fire never got smaller or slower | idem |
| More moisture | the fire never got larger or faster | idem |
| Firebreak, 8 pairs | the fire never got larger | idem |
| Later change, 12 cases | all 420 earlier snapshots unchanged | idem |
| Stress, 40 fast and 4 standard cases | 1,615 snapshots, no fault | the same snapshots; one of its cases (1030) kept a Head fire figure after the fire had stopped (finding F3), and the C# engine does not |
| V2 wind along the slope | 1,957 m/h on the slope, 0.974 of the formula | 0.974 |
| V3 wind across the slope | 5.5 and 3.5 degrees, against 4.1; speed 0.970 and 0.979 of the formula | idem |
| V5 backing at night | 81 m/h at 02:00 against 1,439 at 14:30; downhill 288, flat 24 | idem |
| V15 plume-dominated fire | the power of the fire against the wind (Nc) reaches 100 (Fast) and 95.2 (Standard) | idem |
| V22 head with coupling | Fast 740 and 740 m/h; Standard 1.54 and 1.56 km/h, 53 of 88 flank cells drawn inward | idem |

One rule is stricter than in the TypeScript: a Head fire figure that stays after the fire has stopped is a fault here, where the TypeScript only counts it.

### Group 2: the other scenarios in whole runs, and the three edits

Run on 2026-12-26 on commit 136a7af8 (V21 on aba65af7), and the tests of the TypeScript on the same day for the comparison (53 passed, and its one known miss). Every figure below is the same in both, to the digits that the TypeScript prints.

| Check | Mark | Result in C# and in the TypeScript |
|---|---|---|
| V1 up and down a slope, 10 and 20 degrees | 5 % of the formula | up 1.98 and 3.94 times the flat speed (2 and 4), down 0.667 and 0.568 (0.667 and 0.571) |
| V4 slowing at a crest | 60 % slower within 2 cells | 15.0 km/h before, 0.04 after |
| V6 drainage wind at 03:00 | 60 % of the slopes, valley under 2 m/s | Fast 82 % and 0.63 m/s; Standard 98 % and 0.75 m/s |
| V7 upslope wind by day | 0.8 to 3 m/s in the sun, less in the shade | Fast 0.88 to 1.17 m/s; Standard 1.14 to 1.52 m/s |
| V7 litter, shady side at 14:00 and 15:00 | 1.2 to 3.5 points wetter | 2.2 and 3.0 points |
| V8 gullies by day, warm belt at night | 2 points wetter; 3 points drier and 1 degree warmer | 2.5 points; 25 points and 3.6 degrees |
| V9 spotting distance (P95) at FFDI 25, 50 and 100 | the bands of the TypeScript test | Fast 0.69, 5.57 and 6.15 km; Standard 0.85, 5.20 and 6.17 km |
| V10 sideways runs on a lee slope | 1.5 to 3 km/h, a pulse of 10 to 15 min | 2.86 km/h (0.20 without), 11 min |
| V11 gully against open slope | 1.8 times | 2.23 and 2.13 times |
| V12 wind change | the flank runs as a head within 30 min; card at least 60 min before, length to 20 % | 3.74 km/h before, 4.38 after; card 170 min before, 3.4 km said, 2.93 km measured |
| V13 recent burn, 10 and 20 km/h | slower and weaker inside | speed 0.28 and 0.72, power 0.22 and 0.57 of that outside |
| V14 junction | closes at 399 m/h or more | 614 and 456 m/h (Fast), 946 m/h (Standard) |
| V18 back to half an hour after six hours | the same snapshots, bit for bit | the same |
| Spotting over a ridge | embers go farther over a drop | P95 3.39 km against 3.21 km on flat ground |
| Fuel break of 60 m | no cell burnt beyond | 0 cells (2,644 without the break) |
| Burn scar; one more point of litter | stops the head; faster | stops; 847 against 740 m/h |
| V21 wind scale on flat ground, commit aba65af7 | Fast: every cell to 1 %; Standard: mean to 1 %, every cell to 5 % | Fast: worst cell 0.37 %; Standard: worst mean 0.86 %, worst cell 4.34 % |

V21 first failed in C# (the mean 3.1 % off) because the test read the weather file with a reader that leaves out the winds at 80 to 180 m, the radiation and the boundary layer. With the reader of the TypeScript check it gives the same figures. The engine was not changed.

### Group 3: fixed scenarios, smaller step, finer cells

| Check | Mark | Result in C# |
|---|---|---|
| Six fixed scenarios | every figure within 1 % of the stored one | all six pass (commit aba65af7). In five of them every figure is the stored one, to the last digit. In Katoomba with the 3-D air, the areas and the head speeds are the stored ones, the arrival times differ by less than 0.001 s, and the ember landings by at most 0.7 %. The fingerprint of the whole picture is the same at 17 of the 19 marks |
| Step of 5 s and 2 s, four made-up grounds and two real places | burnt area to 10 % | the same areas as the TypeScript. Seed 601 with a step of 2 s misses the mark in both: 130.32 against 118.08 ha, 10.4 % (known finding F2) |
| Cells of 30 and 20 m against 10 m, the same places | burnt area to 35 %, 20 m not farther than 30 m | the same areas as the TypeScript. The largest difference is at Katoomba: 156.06 ha at 30 m, 213.32 at 20 m, 196.64 at 10 m |

### Group 4: the long stress sweep, and the three tiers

Run on 2026-12-26 on commit a8f27708, with every other check of this page again: 119 tests, all passed. The result of each test and every figure measured are in [`last-run.json`](../../dotnet/Fs.Solver.Tests/Validity/last-run.json).

**Long sweep.** 500 fast cases (19,748 snapshots) and 20 standard ones (455): no fault. The TypeScript gave as many snapshots; 12 of its fast cases kept a Head fire figure after the fire had stopped (finding F3), and here none does.

**Tiers.** Mark: at each hour the burnt area within 35 % of the Fast tier, and 80 % of the burnt blocks of 60 m in both. S30 is the Standard air and H30 the High air on cells of 30 m, H20 the High tier as the app builds it. The figures are the ratio of the areas at the end and the share of the blocks. 8 of 12 meet the mark, the same ones as in the TypeScript. **The 4 misses are at Katoomba, and they are the model, not the port.** Their tests hold them as known misses: they pass now, and fail on the day that a comparison changes side.

| Comparison with Fast | C# | TypeScript (study of 2026-12-23) | Mark in C# | In the TypeScript |
|---|---|---|---|---|
| Katoomba, H20, with embers | 1.377 and 0.630 | 1.481 and 0.679 | misses | idem |
| Katoomba, H20, without embers | 2.044 and 0.491 | 2.008 and 0.502 | misses | idem |
| Katoomba, H30, with embers | 1.342 and 0.661 | 1.435 and 0.690 | misses | idem |
| Katoomba, H30, without embers | 1.013 and 0.971 | 1.010 and 0.965 | meets | idem |
| Katoomba, S30, with embers | 1.418 and 0.705 | 1.389 and 0.702 | misses | idem |
| Katoomba, S30, without embers | 1.031 and 0.963 | 1.020 and 0.956 | meets | idem |
| Warrumbungles, H20, with embers | 1.110 and 0.901 | 1.115 and 0.897 | meets | idem |
| Warrumbungles, H20, without embers | 1.098 and 0.913 | 1.097 and 0.912 | meets | idem |
| Warrumbungles, H30, with embers | 1.119 and 0.893 | 1.120 and 0.892 | meets | idem |
| Warrumbungles, H30, without embers | 1.109 and 0.902 | 1.109 and 0.903 | meets | idem |
| Warrumbungles, S30, with embers | 1.107 and 0.903 | 1.118 and 0.894 | meets | idem |
| Warrumbungles, S30, without embers | 1.104 and 0.907 | 1.103 and 0.908 | meets | idem |

The Fast rows are the same in both. The rows with the 3-D air are not. The study ran on Node 24. The C# engine follows the rounding of Node 22. One row was run again with the TypeScript on both (Katoomba, S30, without embers, hectares after 1, 2 and 3 hours): Node 22 gives 185.04, 598.77 and 946.35, **exactly the figures of C#**; Node 24 gives 185.04, 579.69 and 936.45, those of the study. So a difference in the last digit of the maths of Node moves the burnt area of a 3-D run by 3 % after two hours. The other rows were not run again; the same cause is likely, and with embers a small difference also changes the random draws.

### Not carried over as a test of its own, and why

| Check | Why |
|---|---|
| V16 round and wind-driven fire | `FireSpread/StartWindowTests` has the same marks in longer runs |
| V17 coupling off | the strength of the heat in the air is a constant in C#, so a test cannot change it; with coupling 0 the heat of the fire is never given to the air, and V22 checks that the fire then makes no wind |
| V18, first and third test | the first is in `FireSpread/StartWindowTests`; the third drives the message loop of the browser worker, which the C# application does not have |
| V19 replay | `Sim/ValidationTests` and `Fs.Scenario.Tests/Scenario/BuildTests` |
| V20 speed | `Sim/ValidationTests` has a time budget for each tier; the TypeScript only writes the times down |
| Known inaccuracy of V21 (every cell of the Standard tier to 1 %) | a known miss in the TypeScript too; the test of the marks that it does reach (mean 1 %, cell 5 %) is carried over, and the card names the inaccuracy |
| Browser check | the C# engine does not run in the page |
