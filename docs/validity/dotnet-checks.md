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
