# Method and decision rule

**Written and committed before any fire was run for this study.** Section 7 is filled in after the pilot and before the main runs.
What was done before this page: the code was read, and step 1 (`scripts/map.ts`) was run. Step 1 uses the ground and the vegetation only. No fire is lit in it.

## 1. Question

A cliff is a wall in FireSim: fire cannot burn it. The owner doubted that this is realistic. This study does not ask what is
realistic. It asks: **if cliffs were treated in another way, would the results change enough to matter?**

## 2. How cliffs work today (read in the code)

- A 30 m fire cell is a **wall** when one of three things is true: its landform is Cliff (the 30 m slope is over 45 degrees), or
  30 % or more of its 10 m sub-cells are steeper than 60 degrees (`cliffFraction`), or the 90th percentile of its sub-cell slopes is
  60 degrees or more (`src/fire/terrainFeatures.ts`, `P.cliff` and the mask). The first condition is easy to miss.
- The spread model makes every wall cell non-flammable (`cliffNonFlammable`, `src/fire/spread/params.ts`). Embers fly over walls and
  can light the ground above.
- The fuel map is a second, separate rule: where vegetation is **not mapped**, a cell with `cliffFraction` of 0.5 or more, or a slope of 55
  degrees or more, is "no fuel" (`src/fuel/infer.ts`). Where vegetation is mapped, the mapped class stays, also on a cliff.

## 3. The three treatments

Each is made by changing the scenario that the run receives (`scripts/kit.ts`). Nothing in `src/` changes.

| | What stops the fire | What is changed in the scenario |
|---|---|---|
| **A** as today | today's walls | nothing |
| **B** no cliffs | nothing steep; only ground mapped as no fuel or water | `cliffFraction` and `slopeP90Deg` are zero; the landform Cliff becomes the landform the app's own classifier gives when no slope is called a cliff; the fuel map is built again without the cliff rule. A former wall cell burns with its own mapped vegetation, or with the vegetation the app infers from its canopy and position |
| **C** only bare rock | cells of bare rock | as B, then the cells of bare rock are made walls again (`cliffFraction` = 1). Bare rock is estimator E2 of [spike S6](../../docs/plans/spikes/S6-rock-estimators/README.md): the share of 10 m sub-cells at 55 degrees or more, times (1 minus canopy cover), is 0.5 or more, and the cell is not a chute (a drainage line in a trench, with a rock value of 0.2 or more) |

The slope, the height and the speed-up on slopes are the same in all three. In B and C fire climbs very steep ground with the app's slope
rule, which reaches its cap (16 times) at 40 degrees and is not validated beyond 20 degrees. So **B is an extreme case, not a proposal.**

In C, cells that are partly rock are open and do not slow the fire (the S6 plan wanted them to; that needs a change in `src/`).

## 4. Do the treatments do what they say? (step 1, no fire)

`results/sites.json` holds the counts, `results/map-<site>.svg` the maps. 6 km, 30 m cells, 40,000 cells per site.

| | Katoomba | Kanangra | Grose |
|---|---|---|---|
| wall cells in A | 1,811 | 2,951 | 1,791 |
| wall cells in B | 0 | 0 | 0 |
| wall cells in C | 298 | 455 | 291 |
| today's walls that C opens | 1,515 (84 %) | 2,500 (85 %) | 1,501 (84 %) |
| walls of C that are not walls today | 2 | 4 | 1 |
| cells whose fuel type changes from A to B | 23 | 11 | 47 |
| of these, outside today's walls | 0 | 0 | 0 |

- The second rule (fuel) hardly matters at these sites: only 10 to 46 cells are "no fuel" because they are steep, and all of them are walls already.
  Today's walls carry mapped forest and heath, and only the wall mask stops the fire.
- Building the fuel map again with unchanged inputs gives the same map, byte for byte, at the three sites. So the differences come from the treatment.
- The canopy data covers every cell of the three sites, so rule C applies everywhere.

## 5. The runs

- **Sites:** Katoomba, Kanangra and Grose, bundled data, 6 km, 30 m cells, offline.
- **Weather:** the preset "hot NW wind ahead of a SW change", from 11:00 on 20 December 2025. The change of wind comes later than the longest run (4 h). All winds of the
  forecast (surface and upper levels) are turned by one angle per run. One weather strength only.
- **Starts:** two per site, chosen by a rule on the ground alone (`PLACE` in `scripts/map.ts`): a fire of 60 m radius below the
  escarpment, 250 to 700 m from the wall, with ground at least 120 m higher above it, where the wall is the most continuous along 900 m on each side. **This favours places where
  a wall should matter most.** A result of "little change" is then strong; a result of "much change" holds for such places, not for a random start.
- **Winds:** *up* blows from the start straight to the wall. *Across* is at right angles to it, along the wall.
- **Embers:** on (the app's default) and off.
- **Fixed points:** 60, 300 and 600 m past the top of the cliff, on the line of the fire. A point is reached when one of the 3 x 3 cells around it burns.
- **Seeds:** the same seed numbers in the three treatments. The runs of one seed are not pairs: the random numbers fall differently as soon as the fires differ.

**Measures of a run**

1. *Burnt area* every 10 minutes, counted only on ground that can burn in all three treatments. Opening the wall cells then adds no area by itself. The
   total area is kept too.
2. *Arrival time* at the three fixed points. The point at 300 m decides. A run that never gets there counts as the end of the run,
   so a difference is then "at least" this much.
3. *Crossing:* 10 cells (0.9 ha) of the ground above have burnt: ground within 900 m of the top, not more than 50 m below it, joined
   to the first fixed point without passing a wall. It does not matter how the fire got there (up the cliff, around it, or by embers).

## 6. The decision rule

A **group** is one site, start, wind and ember setting. In each group, A is compared with B, and A with C.

**A measure "matters" in a group when both are true:**

| | Larger than the seeds | Large for a firefighter |
|---|---|---|
| arrival at 300 m past the top | the difference of the means is more than 1 standard deviation between seeds (pooled), and a two-sided permutation test gives p < 0.01 | 15 minutes or more |
| burnt area at the end | the same | 20 ha or more, **and** 25 % or more of the area in A |
| crossing | Fisher's exact test gives p < 0.01 | 50 points or more (for example 2 of 8 against 6 of 8) |

A group matters when at least one measure matters.

**Why these sizes.** They are my judgement, not a standard: 15 minutes is about the time to warn a crew and move it, and 20 ha at 25 % is a fire a
crew would report as a different fire. The result is also given for half and for double these sizes, so that a reader with another view can use it.

**From groups to an answer.** The groups with embers on decide, because that is how the app runs. There are 12 (3 sites, 2 starts, 2 winds). A
comparison matters when **3 or more of the 12 groups** matter, at **2 or more of the 3 sites**. If fewer do, the answer is "little", and the exceptions are listed.

| A against C | A against B | Conclusion |
|---|---|---|
| matters | any | "They change this much, here is a plan for H-sim" |
| little | matters | "Whether cliffs exist matters, but the bare-rock rule gives nearly today's results": close H-sim |
| little | little | "Cliffs change little here": close H-sim |

(H-sim is the planned change of the wall rule, plan 9d.4. It is A to C.) The groups with embers off are reported, and explain how the fire
gets up, but do not decide. **No outcome says which treatment is right.** That needs somebody who knows how fire behaves on these cliffs.

If a set is cut short, the rule is applied to the groups that have at least 8 seeds in each treatment, and what is missing is said.

## 7. The pilot, and what it may decide

The pilot is Katoomba, start 1, both winds, embers on and off, the three treatments, seeds 901 and 902, 4 h, on the fast and the
standard air. Its runs are not used in the results. It decides only these three things:

1. **How long:** the shortest of 2, 3 or 4 hours in which the fire of treatment B with the wind *up* reached the farthest point in every pilot run. If none did, 4 h.
2. **What the seed changes when embers are off.** If the results are the same for the two seeds, one seed is run. If not, as many as with embers on.
3. **Which air, and how many seeds:** the whole set must fit in about 90 minutes with 6 processes. First choice: the standard air (what the app uses by default),
   two starts, 8 seeds. If that does not fit: the fast air (what a slow phone uses) for the full set, with as many seeds as fit, up to 16, and a check on the standard air at one site.

**Filled in after the pilot (48 runs, none failed) and before the main runs:**

1. **2 hours.** With no cliffs and the wind up, the fire reached the farthest point after 20 to 21 minutes in all 8 runs. So a run ends two hours after the start of the fire.
2. **The seed does change a run without embers**, but little: with embers off, two seeds gave areas 0 to 5 % apart. The random numbers left are burning debris that rolls down
   steep ground, the pulses of fire that runs sideways on lee slopes, and the chance that fire jumps a road or a creek. So the runs without embers get as many seeds as the others.
3. **The standard air, two starts, 8 seeds (1 to 8): 576 runs.** A run of 4 h took 46 to 115 s on the standard air (6 at a time), 9 to 30 s on the fast air. At 2 h
   the set should take about 65 minutes. Nothing planned has to be left out.

Seen in the pilot, and said here because it was seen before the main runs: the treatments differ a lot at this start. **The rule of section 6 was not changed.** Also seen: the
fire reaches the edge of the 6 km area after 37 to 111 minutes where it gets above the cliff. From then on its area is cut off, and the area at the end
understates the difference. So the area at 60 minutes is reported next to the area at the end. The end still decides.
