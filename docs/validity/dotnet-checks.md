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
