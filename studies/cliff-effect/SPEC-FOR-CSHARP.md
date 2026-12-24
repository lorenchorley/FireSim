# Specification for the C# port: steep slopes covered by trees are not walls

**Status.** Proposed by the evidence study ([EVIDENCE.md](EVIDENCE.md)). Not in the TypeScript app, which is frozen. It changes results: record the stored reference results again after it, and say so in the release notes.

**In one sentence.** A cell that is a wall today stops being one when trees are known to cover it and it is steep but not cliff-steep. Every other wall stays a wall.

## 1. The rule

For one fire cell (30 m):

| Symbol | Meaning | Unit | Where it comes from in the current code |
|---|---|---|---|
| `s` | slope of the cell | degrees | `Terrain.slopeDeg` |
| `f` | share of the 10 m sub-cells steeper than 60 degrees | 0 to 1 | `Terrain.cliffFraction`, else `subCellSlopeStats` |
| `p` | 90th percentile of the 10 m slopes | degrees | `Terrain.slopeP90Deg`, else `subCellSlopeStats` |
| `v` | the canopy data is valid here | yes or no | `canopy.valid` from `loadCanopyLayer` |
| `c` | canopy cover: share of the ground with trees of 2 m or more | 0 to 1 | `canopy.cover` from `loadCanopyLayer` |

```
wallToday = (s > 45)  or  (f >= 0.3)  or  (p >= 60)                      (as now)
opens     = wallToday  and  v  and  (c >= 0.7)  and  (s <= 60)  and  (f < 0.3)
wall      = wallToday  and  not opens
```

If `v` is no, or `c` is not a number, the cell keeps today's rule.

## 2. Parameters

| Name | Value | Unit | Source | Status |
|---|---|---|---|---|
| wall slope | 45 (strictly more) | degrees | FireSim, `cliffSlopeDeg` in `src/terrain/analysis.ts` | unchanged; an assumption |
| wall share | 0.3 (or more) | share | FireSim, `P.cliff.minFraction` in `src/fire/terrainFeatures.ts` | unchanged; an assumption |
| wall percentile | 60 (or more) | degrees | FireSim, `P.cliff.p90SlopeDeg` | unchanged; an assumption |
| sub-cell slope | 60 (strictly more) | degrees | FireSim, `P.cliff.subCellCliffDeg` | unchanged; an assumption |
| **cover to open** | **0.7 (or more)** | share | chosen in [EVIDENCE-METHOD.md](EVIDENCE-METHOD.md), section 3, before any fire data was measured. The cells it selects burnt like their surroundings | new; not fitted |
| **slope to open** | **60 (or less)** | degrees | idem | new; not fitted |
| **share to open** | **0.3 (less than)** | share | idem; the same number as the wall share | new; not fitted |

No number here was tuned to make a result look better. No other value was tried against fire data.

## 3. What an opened cell is

It is ordinary ground in every respect, not a special class:

1. **Landform.** If its landform is `Cliff`, it takes the class it has when nothing is called a cliff (the same classifier with the cliff slope out of reach). Ridges, spurs and gullies are read from the landform, so this matters.
2. **`cliffFraction` and `slopeP90Deg`** are set to 0 for this cell. Then the wall mask, the "cliff" note of the fuel map (`CTX_CLIFF`) and the fuel rule all agree.
3. **Heights and slopes do not change.**
4. **Fuel.** The normal rules. Mapped vegetation keeps its mapped class. Where the class is worked out from the ground (`inferCell`), its own limit stays: 55 degrees or more is bare ground. So a few opened cells still cannot burn (1 to 4 per site, see section 6).
5. **Speed.** The normal slope rule: `SF = min(16, 2^(angle/10))`. The factor stops growing at 40 degrees. **No new speed is given, because no measurement was found.** Heads on more than 20 degrees stay marked "not validated".

## 4. Where it goes

In the current code, for orientation:

- `buildScenario` in `src/scenario/build.ts`: after `loadCanopyLayer`, before `buildFuelMap`. Both need the changed terrain, and the terrain of the scenario must be the changed one.
- Nothing else changes. `computeTerrainFeatures` makes the `cliff` mask from the terrain. `FireSpreadModel.refreshStaticFuel` reads it (`cliffNonFlammable`).
- Do it once, when the scenario is built. **Do not use the cover of the fuel map while the simulation runs:** a user can edit the fuel, and cutting trees must not turn a slope into a cliff.
- The working version used for the measurements is `scripts/cliffRule.ts` (the rule) and `terrainOpened` / `openWalls` in `scripts/kit.ts`.

## 5. Cases for a unit test

Made by running `scripts/cliffRule.ts` (`results/spec-cases.json`).

| Case | s | f | p | v | c | wallToday | opens | wall |
|---|---|---|---|---|---|---|---|---|
| gentle forest | 20 | 0 | 28 | yes | 0.9 | 0 | 0 | 0 |
| steep forest, at the edge of today's rule | 45 | 0 | 50 | yes | 0.9 | 0 | 0 | 0 |
| steep forest | 48 | 0 | 54 | yes | 0.9 | 1 | 1 | 0 |
| steep forest, cover exactly at the limit | 48 | 0 | 54 | yes | 0.7 | 1 | 1 | 0 |
| steep, cover just under the limit | 48 | 0 | 54 | yes | 0.69 | 1 | 0 | 1 |
| steep, no canopy data | 48 | 0 | 54 | no | 0.9 | 1 | 0 | 1 |
| steep, cover is not a number | 48 | 0 | 54 | yes | NaN | 1 | 0 | 1 |
| bare rock face | 62 | 0.67 | 74 | yes | 0.1 | 1 | 0 | 1 |
| trees on a slope of exactly 60 degrees | 60 | 0.22 | 63 | yes | 0.8 | 1 | 1 | 0 |
| trees on a slope over 60 degrees | 60.5 | 0.22 | 63 | yes | 0.8 | 1 | 0 | 1 |
| moderate slope with a small steep step, trees | 38 | 0.22 | 62 | yes | 0.85 | 1 | 1 | 0 |
| cliff line with trees on its ledges | 50 | 0.33 | 66 | yes | 0.85 | 1 | 0 | 1 |
| steep part exactly at the limit | 50 | 0.3 | 61 | yes | 0.85 | 1 | 0 | 1 |

**Beware of single precision.** The app stores `c`, `s`, `f` and `p` as 32-bit numbers. 0.7 stored that way is slightly less than 0.7 in 64 bits. The cases use 64-bit numbers. In C#, compare like with like (`0.7f`), or the case "exactly at the limit" fails.

## 6. Whole-site check

30 m cells, 6 km sites, the bundled data (`results/evidence-rules.json`, made by `scripts/evidence-rules.ts`). A correct port gives the same counts, if its slopes and its canopy resampling are the same.

| Site | Walls today | Opened | Walls left | Opened but still bare ground |
|---|---|---|---|---|
| Katoomba | 1,811 | 433 | 1,378 | 2 |
| Kanangra | 2,951 | 1,112 | 1,839 | 1 |
| Grose | 1,791 | 359 | 1,432 | 4 |

Two properties to test: no cell is a wall that was not one before, and without canopy data the mask is exactly today's.

## 7. How far the evidence goes

**Supported.** Ground of this kind burns when the ground around it burns: burnt share 0.99 to 1.02 times that of the open ground, in six places (2019-20 fires, 3,933 cells). Its burn pattern is close to that of its steep neighbours. No source read in full says the opposite.

**Not established.**

- That fire *climbs* it. The map shows the final burnt area, not the direction. Fire may have come down, or embers may have lit it.
- How fast fire moves on it. The slope rule has not been checked above 20 degrees. The outlines of past fires end at such slopes 2 to 4 times as often as on other ground, so real fires may be slower there than this rule makes them.
- The exact limits (0.7, 60 degrees, 0.3). Other limits were not tried.
- Mild weather. All the fires measured burnt in the drought of 2019-20.
- Other countries and other rock. All six places are in New South Wales.
- Every wall that stays. Real fires pass through gaps, ledges and gullies in cliff lines, and this rule does not add them. So the simulation can still show ground as unburnt that would burn.

## 8. Words that go with it

> A cliff, or very steep ground, is a wall in this app: fire on the ground cannot cross it, only embers do. Steep slopes that trees are known to cover are not walls. Real fires also get past cliffs by ledges and gullies that this app does not see. Ground that stays unburnt above a cliff is not a sign of safety.
