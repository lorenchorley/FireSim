# How a new fire speeds up: the method

**Question.** FireSim lets every new fire start at 10 % of its full speed and come closer to it with a Canadian constant. Which rule do the published measurements support, and does it do better on real fires?

This page was written and committed **before** the new rule was run on any fire. The result is in `RESULTS.md`.

The TypeScript app is frozen. Nothing under `src/` is changed. The rule is tried as a patch (`fire-start-rule.patch`) that only the test copy in the container receives. What a C# version needs is in `SPEC-FOR-CSHARP.md`.

**What was already known when this was written.** The earlier study ([`../annaburroo/RESULTS.md`](../annaburroo/RESULTS.md)) showed that today's rule gives 28 % of the measured speed on 120 line fires, that no rule at all gives 23 % too much, and that the real fires took
about 40 seconds to get going. So the size of the correction that would pass was known. The constants below were still taken from publications, not from that gap. The 24 point fires of the same collection had not been looked at, beyond their number and names.

## 1. What the sources say

"Read" means read through a page reader, which answers questions about the page. "Abstract" means only the abstract. "Second hand" means what another paper or a search result says about it.

| Source | How it was seen | What it gives |
|---|---|---|
| Gould and Sullivan (2026), Int. J. Wildland Fire 35(8), WF25157 | read | 192 fires lit at a **point** in dry eucalypt litter (McArthur, 1961 to 1971). `R(t) = Rss (1 − e^(−b t))` fits best. Table 5 gives `b` by wind, moisture and fuel load. Times to 80 % of full speed: 7 to 42 minutes |
| the same, about Gould and others (1996) | second hand | lines of 50, 100 and 200 m reached a near-steady speed after 5 to 10 minutes; the point fire lagged until it had the size of the 50 m line, after about 23 minutes |
| the same, about Cheney and Gould (1995) and Sullivan and others (2018) | second hand | grass from a point: "as short as 5–10 min"; short, fully cured grass: 50 to 80 seconds |
| Cheney and Gould (1995), 487 periods of grass fire spread | abstract | speed depends on the wind **and on the width of the head**; the width needed grows with the wind; the time needed varies a lot |
| Gould, Cruz and Sullivan (2024), the Annaburroo data paper, WF23100 | read | the authors turned observed speed into steady speed with the head width; how lines were lit (two people at about 2 m/s: 15 to 20 s for 50 m); 24 fires were lit with a match |
| Annaburroo data (10.25919/ycd3-w209) | read | the authors' own pairs of observed speed, steady speed, head width and wind, for 121 line fires |
| Cheney, Gould and Catchpole (1998), width formula | second hand | see section 2. The paper could not be opened |
| Anderson and others (2015), shrubland, line-length correction | second hand (equation 4 of a 2022 paper in *Fire* 5(2), 46, read) | `Rss = R (1 + 9 e^(−0.00316 L²))`, L in m |
| McCaw, Gould and Cheney (2008), Project Vesta | second hand | fires lit as 120 m lines came close to their potential speed within about 2 minutes after the line was complete |
| Canadian FBP system, program `cffdrs` | read (source code and manual) | the 0.115 curve is used **for point fires only**. `Accel` is "1 = point, 0 = line", and a line gets the full speed at once |
| McAlpine and Wakimoto (1991) | second hand (Sullivan's review, read) | wind tunnel; the laboratory times were much shorter than field times. Nothing on lines was found |

**What follows.** Two things are at work. A **line** already has a wide head, so it starts near full speed. A **point** fire must first grow. FireSim uses the point curve for both. That goes against the system the constant comes from.

## 2. The rule

Each burning place carries a **growth number** `G` (no unit). The share of full speed is `b = max(0.1, 1 − e^(−G))`. `G` grows with time: `dG/dt = k`. A cell that the fire reaches takes the largest `G` of its burnt neighbours.
Only two things depend on the fuel: the start value `G0` (from the width `W` of what was lit) and the growth rate `k`.

`W` is the greatest distance between two points of the ignition: 0 for a point or a spot fire, the length for a straight line, the longest diameter for an area. The start share is at most 0.9, as today.

| Fuel | Start share for a width W | Growth rate k (per minute) |
|---|---|---|
| **Grass** | `e^(−c/W)`, `c = 0.859 + 2.036 U2` (m), U2 = wind at 2 m in m/s = U10 / 1.25, not above 7.1 | **0.215** |
| **Eucalypt forest** | `1 − e^(−k · 23 min · W/50 m)` | from Table 5 of Gould and Sullivan (2026), below |
| **Heath and shrub** | `1 / (1 + 9 e^(−0.00316 W²))` | 0.115 (as today: no evidence found) |
| **Pine** | `1 − e^(−k · 23 min · W/50 m)` | 0.115 (as today: the constant is Canadian and for conifers) |

Forest `k`: U1.5 is the wind in the forest = U10 / (the wind reduction factor of the fuel). Up to 1.2 m/s the low value, from 2.6 m/s the high value, a straight line between.

| Dead fuel moisture | Fine fuel (surface + near-surface) | Low wind | High wind |
|---|---|---|---|
| up to 7.5 % | up to 12.5 t/ha | 0.052 | 0.18 |
| up to 7.5 % | above 12.5 t/ha | 0.106 | 0.18 |
| above 7.5 % | any | 0.037 | 0.18 |

The doubling of `k` in the eruptive regime stays as it is (no evidence was looked for).

**Where each number comes from.**
- Width formula for grass: the constants were remembered, and a search result showed that the 1998 paper has this equation, but with damaged characters. So they were checked against the authors' own 121 pairs: the formula gives 0.97 to 1.08 times the authors' share (middle value 1.003). The authors' table stops growing at c = 14.3 m for the strongest winds.
- 1.25: middle value of U10/U2 of the same 121 fires. This is an input, not a result. 7.1 m/s is the strongest wind of the data. Holding it above that is a judgement, on the fast (safe) side.
- 0.215: "5–10 min" taken as the time to 80 %, middle 7.5 minutes: `ln 5 / 7.5`. **A judgement**: the text does not say which share is meant, and it says "as short as".
- 0.18: the three high-wind values of Table 5 (0.187, 0.248, 0.175) weighted by their standard errors (0.119, 0.320, 0.073). They are poorly known. 1.2 and 2.6 m/s are the mean winds of the two wind classes.
- 23 minutes for 50 m: one comparison of one set of fires, second hand. That the head start grows in proportion to the width is **a judgement**.

**No constant is fitted here to the Annaburroo speeds.** But the CSIRO authors made the width formula partly from these fires. So a pass on them shows that the rule is right for such fires. It is not an independent proof. A split in two halves is not needed.

## 3. The fires

1. **The 120 line fires** of `../annaburroo/fires.csv`, same runs, same measure (whole-fire speed), 10 m and 30 m cells.
2. **The 24 point fires** of the same collection (ignition length 0 in `Burn_Period_Data.csv`). Wind at 10 m = 1.25 × the mean of the 2 m winds of the fire's rows; moisture, curing, load: the mean of the rows. A fire is left out only if a value it needs is missing, and it is named. Three sets: today's rule, the new rule, no rule. 10 m cells.
3. **Forest and heath: no fire data were found that can be run.** A flat arrival test shows what the new rule does there (point and 200 m line). It has no mark.

## 4. Pass marks

The three marks of the Annaburroo study, unchanged: **typical error at most 30 %, bias between −20 % and +20 %, at least 68 % of the fires within 35 %.**

- **Grass, line:** the marks apply to the 120 fires with 10 m cells. All three must be met.
- **Grass, point:** the same marks are reported. 24 fires with wind that is less well known are a weaker test. The new rule is kept for points if its typical error **and** the size of its bias are both smaller than with today's rule. If not, points in grass keep 0.115.

**The new rule is rejected for a case if:**
- a mark is missed on the 120 line fires;
- a cell burns earlier than in the same run without any rule (more than 1 % earlier): the fire would be faster than its steady speed;
- the results depend on the cell size more than today: the bias at 30 m differs from the bias at 10 m by more than 10 points;
- a property or convergence test of `src/sim/validation` fails with the patch and passes without it, unless the test states today's rule itself;
- the runs take more than 5 % longer.

Nothing in the rule is changed after the first run on fires. If a fault is found in the scripts or the patch, `RESULTS.md` says what it was and gives both results.
