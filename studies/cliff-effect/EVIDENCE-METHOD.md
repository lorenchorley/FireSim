# Evidence study: method and decision rule

**Written and committed before any fire data was measured.** Seen before this page was written: the names and the coverage of the data services, one test picture near Mount Tomah (to
check that the colours can be read), the counts from the ground alone (section 3), and a first round of reading. The results are in [EVIDENCE.md](EVIDENCE.md).

## 1. Question

In FireSim a wall cell never burns (rule: [METHOD.md](METHOD.md), section 2). Do real fires in this kind of country behave like that? Three separate questions:

- **E1.** Does the ground on our wall cells burn, when everything around it burnt?
- **E2.** Does a fire end at a wall more often than on other steep ground?
- **E3.** How often did a past fire burn on both sides of a wall, with no other way round inside its own burnt area?

## 2. Data (open, no account; fetched by `scripts/evidence-fetch.mjs`, not committed)

| Data | Source | Use |
|---|---|---|
| Fire extent and severity (FESM), fire years 2016-17 to 2025-26, 10 m, from Sentinel-2 | NSW Government map service `Fire/FESM` (CC BY) | burnt or not, at 10 m |
| Outlines of past wildfires, 1950s to today | NSW Government map service `Fire/NPWS_Fire_History` (CC BY) | burnt or not, coarse, many fires |
| Ground heights, 5 m model | NSW Spatial Services `NSW_5M_Elevation` (CC BY) | the walls |
| Canopy height (Meta and WRI, CC BY) | bundled with the app | the kinds of wall |

**Places.** The nine bundled sites (9 km each), and one region of 45 km around the upper Blue Mountains (Megalong, Jamison, Kedumba and Grose valleys). The region contains the
sites Katoomba, Grose and Tomah, so it repeats part of their data. It is a second look, not an independent one.

**A burnt cell** is one where FESM says low, moderate, high or extreme severity. "Unburnt" and "outside the mapped fire" both count as not burnt.

## 3. The walls and their kinds

The wall mask is made by the app's own functions. The script stops if it is not the same as the app's mask, cell for cell.

| Kind | Rule | Stands for |
|---|---|---|
| **rock** | wall, and (share of 10 m sub-cells at 55 degrees or more) x (1 - canopy cover) is 0.5 or more (estimator E2 of spike S6) | a bare rock face |
| **forest** | wall, canopy cover 0.7 or more, 30 m slope at most 60 degrees, and less than 30 % of the sub-cells over 60 degrees | a steep slope with forest |
| **broken** | every other wall | cliff lines with ledges, gullies and passes |
| **only45** | wall only because the 30 m slope is over 45 degrees (needs no canopy data, so it can be used in the region) | close to "forest" |

Counts from the ground alone, before any fire data (300 x 300 cells per site; `evidence.ts ... ground`):

| | walls | only45 | rock | forest | broken | control pairs | closed pairs |
|---|---|---|---|---|---|---|---|
| Katoomba | 2,910 | 835 | 494 | 687 | 1,729 | 566 | 211 |
| Grose | 4,193 | 1,176 | 865 | 900 | 2,428 | 1,296 | 196 |
| Tomah | 2,337 | 1,005 | 42 | 1,234 | 1,061 | 1,381 | 15 |
| Kanangra | 3,800 | 2,232 | 554 | 1,678 | 1,568 | 2,935 | 8 |
| Gospers | 504 | 464 | 0 | 476 | 28 | 985 | 2 |
| Budawangs | 1,087 | 582 | 248 | 304 | 535 | 1,015 | 44 |
| Barrington | 737 | 591 | 0 | 632 | 105 | 2,547 | 0 |
| Warrumbungles | 316 | 205 | 74 | 43 | 199 | 1,152 | 0 |
| Thredbo | 4 | 2 | 1 | 1 | 2 | 1,708 | 0 |

So long closed walls exist mainly at Katoomba, Grose and Budawangs. E2 rests on those places and the region.

These are estimates. S6 found no estimator of bare rock that passed its own test.

## 4. Measurements

All numbers are in `M` at the top of `scripts/evidence.ts`.

**E1, the ground itself.** A cell is *surrounded by fire* when 90 % or more of the open ground (not wall) in the 7 x 7 cells around it burnt, without the 3 x 3 cells in the middle. Among
surrounded cells: burnt share of the wall cells divided by burnt share of the open cells. 1 = walls burn like the rest. 0 = they never burn, as in FireSim. Per unit (one site, one fire
year) with at least 2 % of the open ground burnt and 50 surrounded wall cells. Range: 95 %, from drawing 900 m blocks again 1,000 times.
Two checks: *inner* cells (all 8 neighbours are walls too, so the 10 to 20 m pixels do not mix with ground beside the cliff), and the fire picture moved by 30 m in four directions.

**E2, where the fire ends.** Every 90 m a pair of patches of 3 x 3 cells, 240 m apart, straight up the slope, the upper one at least 87 m higher (20 degrees). *Control:* no wall on the
line. *Closed wall:* a wall on the line, and the shortest way round over open ground is more than 720 m (three times the straight line), or none within 2,400 m ("far"). *Open wall:* a shorter
way round. Counted: pairs with at least one burnt patch. "Stops going up" = the share of pairs with the lower patch burnt where the upper one is not. "Ratio" = that share for walls divided
by that share for the control. Range: 95 %, from drawing the units (sites and 9 km tiles, or fires) again 1,000 times.

**E3, both sides.** Fires of 100 ha or more whose whole outline lies inside the region. Take the wall cells out of the burnt area and see which burnt ground still hangs together (8 directions). Counted:
parts of 10 ha or more that are cut off from the largest part.

**What this cannot tell.** A map of the final burnt area does not say *how* the fire crossed. Fire on the ground, an ember, a rolling log, a backburn lit on the other side and a long
way round all look the same. E1 is the least touched by this: embers can light a cell, but they do not light nearly every steep cell. It also does not say how fast, or whether the fire went
up or down. A wall cell that burnt from the top down does not prove that fire climbs it.

## 5. Decision rule

**Step 1, per kind of wall, from the severity map (pooled = the plain mean over the units that have at least 50 surrounded cells of that kind; at least 3 units are needed).**

| E1 | Name |
|---|---|
| pooled ratio 0.75 or more, and at least 0.5 in three quarters of the units | burns like its surroundings |
| pooled ratio 0.25 or less | does not burn |
| anything else | burns in part |

If moving the picture by 30 m changes the name, the name is "not certain".

**Step 2, per kind, from E2 (severity map, sites; closed pairs).** *Holds:* the ratio going up is 2 or more and its range stays above 1. *Does not hold:* the ratio is below 1.25. Else *unclear*. Fewer than 50 pairs: *unclear*.

**Step 3, the two together, then the documents.**

| E1 | E2 | The measurement supports |
|---|---|---|
| burns like its surroundings | does not hold, or unclear | no wall |
| burns like its surroundings | holds | a slower passage |
| burns in part | any | a slower passage |
| does not burn | holds | a wall |
| does not burn | does not hold, or unclear | the rock does not burn, but the fire gets past it: a wall in the cell, with gaps |

**Step 4, "never crossed on the ground" as a whole.** Today's rule is called *contradicted* if (a) forest or broken walls burn like their surroundings, or (b) in "far" closed pairs, both sides burnt in
half or more of the pairs. (b) alone is weak, because embers and backburns also do it.

**Step 5, a change of the rule** is recommended only if step 3 gives "no wall" for at least one kind of today's walls, and no source that was read in full says the opposite for that kind. The change is then
limited to the kinds with "no wall".

**Unsafe errors.** Ground that the app shows as safe and that burns is worse than the opposite. So: when a kind falls between two names, the name that lets the fire through is used for the
recommendation, and this is said. This cannot turn weak evidence into a new rule by itself: then the recommendation is words in the app, not a new rule.

The outlines (E2 and E3 on past fires) are a check on more fires and more kinds of weather. They do not decide: the outlines are drawn coarsely, and people often draw them along cliffs.
