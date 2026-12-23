# Results: cliffs change the results a lot

576 runs, 2026-12-23. The method and the decision rule are in [METHOD.md](METHOD.md). They were committed before the runs, and the rule was not changed.

## The short answer

**They change this much, here is a plan for H-sim.** (This is the first of the three conclusions that METHOD.md section 6 allows.)

- With embers on, going from today's walls (A) to "only bare rock stops the fire" (C) matters in **11 of 12** groups, at all 3 sites. The rule asked for 3 groups at 2 sites.
  With half the sizes of the rule it is 11 of 12, with double the sizes 10 of 12. So the answer does not hang on the sizes I chose.
- **Minutes.** With the wind blowing up to the cliff, the fire is 300 m past the top after **14 to 18 minutes** in C. In A, at five of the six starts, it gets there
  **at least 76 to 106 minutes later** on average, or not within the 2 hours. At the sixth start there is no difference.
- **Hectares.** After 2 hours the fire in C is **1.1 to 14 times** as large as in A. The middle value is about 2.2 times.
- **Crossing.** At four of the six starts today's walls close the escarpment completely inside the 6 km area. There the fire got above in **14 of 64** runs of A with embers on, in **0 of 64** with embers
  off, and in **all 128** runs of C. So today only embers take a fire up these cliffs, and only with the wind blowing up to them (0 of 32 with the wind across).
- **The bare-rock rule is close to having no cliffs.** B and C do not differ by the rule in any group. In C the rock is a broken line, and the fire goes through the gaps.

**This does not say which treatment is right.** The model gives two very different fires, and the study cannot tell which is nearer to a real one. That
needs somebody who knows how fire behaves on these cliffs.

## The groups with embers on

These 12 groups decide. A = as today, B = no cliffs, C = only bare rock. 8 seeds each. Area: mean ± standard deviation between seeds. "≥" and (k/8): only k runs got
there, and the others count as 2 hours. The number after the site is the start, and "up" or "across" is the wind.

| Site, start, wind | Area at 2 h, ha: A | B | C | Arrival at 300 m, min: A | B | C | Above the cliff: A | B | C | A to B matters | A to C matters |
|---|---|---|---|---|---|---|---|---|---|---|---|
| Katoomba 1, up | 396 ± 229 | 754 ± 7 | 828 ± 15 | ≥ 94 (3/8) | 15 | 18 | 6/8 | 8/8 | 8/8 | **yes** (arrival, area) | **yes** (arrival, area) |
| Katoomba 1, across | 158 ± 16 | 433 ± 7 | 403 ± 9 | never | 39 | 53 | 0/8 | 8/8 | 8/8 | **yes** (arrival, area, crossing) | **yes** (arrival, area, crossing) |
| Katoomba 2, up | 567 ± 224 | 1,495 ± 82 | 1,363 ± 65 | ≥ 96 (2/8) | 18 | 17 | 7/8 | 8/8 | 8/8 | **yes** (arrival, area) | **yes** (arrival, area) |
| Katoomba 2, across | 577 ± 10 | 776 ± 11 | 754 ± 17 | never | never | never | 0/8 | 8/8 | 8/8 | **yes** (area, crossing) | **yes** (area, crossing) |
| Kanangra 1, up | 279 ± 15 | 1,100 ± 9 | 1,071 ± 10 | never | 14 | 14 | 8/8 | 8/8 | 8/8 | **yes** (arrival, area) | **yes** (arrival, area) |
| Kanangra 1, across | 743 ± 12 | 954 ± 12 | 903 ± 10 | never | 97 | 102 | 8/8 | 8/8 | 8/8 | **yes** (arrival, area) | **yes** (arrival) |
| Kanangra 2, up | 1,230 ± 30 | 1,328 ± 22 | 1,357 ± 24 | 14 | 14 | 14 | 8/8 | 8/8 | 8/8 | no | no |
| Kanangra 2, across | 512 ± 18 | 1,132 ± 29 | 1,043 ± 53 | never | never | never | 8/8 | 8/8 | 8/8 | **yes** (area) | **yes** (area) |
| Grose 1, up | 33 ± 0 | 446 ± 5 | 454 ± 5 | never | 17 | 17 | 0/8 | 8/8 | 8/8 | **yes** (arrival, area, crossing) | **yes** (arrival, area, crossing) |
| Grose 1, across | 74 ± 0 | 577 ± 36 | 524 ± 18 | never | 102 | 102 | 0/8 | 8/8 | 8/8 | **yes** (arrival, area, crossing) | **yes** (arrival, area, crossing) |
| Grose 2, up | 147 ± 255 | 958 ± 7 | 931 ± 7 | ≥ 109 (1/8) | 15 | 16 | 1/8 | 8/8 | 8/8 | **yes** (arrival, area, crossing) | **yes** (arrival, area, crossing) |
| Grose 2, across | 370 ± 10 | 536 ± 6 | 538 ± 3 | never | never | 119 | 0/8 | 8/8 | 8/8 | **yes** (area, crossing) | **yes** (area, crossing) |

![When the fire reaches the point 300 m past the top, one dot per run](results/fig-arrival.svg)

![Burnt area over time in the 12 groups with embers on](results/fig-area.svg)

- **After 1 hour** the difference is already there: 21 ha against 299 ha at Kanangra 1 with the wind up, 24 against 348 at Grose 1.
- **The one group that does not matter** is Kanangra 2 with the wind up. The wall there is short, and there is open ground beside it: the way round is 445 m, against 420 m
  straight. With the wind across, the same start does matter: the fire meets longer walls later, and burns 1,043 ha in C against 512 in A.
- **Embers off** gives the same picture: 11 of 12 groups matter. The tables are in [results/tables.md](results/tables.md).
- **What the seed does.** With embers off the seeds change the area by a few percent at most. With embers on they change it little in B and C, but a lot in A with the wind up at
  Katoomba and Grose 2: there it is a matter of luck whether an ember lights the plateau.

## Why the difference is so large

Counts from the ground alone ([results/sites.json](results/sites.json)). "Way up" is the shortest way on open cells from the start to the first fixed point, 60 m past the top.

| | Katoomba 1 | Katoomba 2 | Kanangra 1 | Kanangra 2 | Grose 1 | Grose 2 |
|---|---|---|---|---|---|---|
| straight line, m | 465 | 480 | 375 | 420 | 436 | 435 |
| way up in A, m | none | none | 2,051 | 445 | none | none |
| way up in C, m | 615 | 525 | 422 | 420 | 424 | 465 |
| way up in C if cells that are 10 % rock or more were closed too, m | 675 | 525 | 849 | 470 | 477 | 465 |

The last line is about H-sim: it would slow the fire in partly rocky cells, which C does not do. At every start there is a way up that avoids those cells. So I
expect the slowing to change the figures of C, but not to close the cliff. That was not run.

A second reason: 29 % of today's wall cells at Katoomba and Grose, and 52 % at Kanangra, are walls **only** because the 30 m slope is over 45 degrees, and not by the two rules on steeper ground inside the cell.

## A plan for H-sim

H-sim is the change of the wall rule described in plan 9d.4. The study shows that the rule matters, and that the planned rule would remove most of what cliffs do today. So the
rule must be right before it is built.

1. **Ask first.** Show somebody who knows these escarpments the three maps, and ask for each start: on such a day, would the fire get up here? On the ground, or by embers only? In minutes, in hours, or not at all?
   Ask the same person to label again the 80 tiles of spike S6. S6 found that no estimator of bare rock passed its own test.
2. **Write down the expected answer per start** from step 1. It is the pass mark. Today there is none.
3. **Try rules between A and C with this harness**, without touching `src/`: for example canopy counted only below a certain steepness, or another rock threshold.
   One more rule costs 96 runs with embers on, about 12 minutes with 6 processes.
4. **Build the rule that passes**, as in 9d.4: `rockFraction`, the slowing in partly rocky cells, chutes, the card text. Without canopy data today's rule stays. Then run this study again on the built version.
5. **It changes results.** It needs the owner's word (decision D23), stored reference results must be recorded again, and the release notes must say so.

If nobody can answer step 1, do not build H-sim. Keep today's rule and say plainly in the app what it does (see the next section).

**Until then**, a learner should know this: in FireSim a cliff stops a fire on the ground completely. Only embers cross it. A plateau that stays unburnt above a cliff is not a sign of safety.

## For the claims register

> **C-CLIFF-WALL** (area: Fire spread; status: **known gap**)
>
> *Claim:* Fire on the ground cannot climb a cliff. Every 30 m cell steeper than 45 degrees, or with enough ground steeper than 60 degrees inside it, is a wall, also where trees cover it. Only embers cross it.
>
> *Source:* `src/fire/terrainFeatures.ts` (`P.cliff`), `src/fire/spread/params.ts` (`cliffNonFlammable`); an assumption of FireSim, not taken from measurements.
>
> *Compared with:* two other treatments in the same model (no cliffs; only bare rock stops the fire). Not with real fires.
>
> *Known error:* The choice changes the results a lot. In 576 runs at six starts below escarpments (Katoomba, Kanangra, Grose; one hot, windy day; 2 hours), letting fire through everything but bare rock changed the arrival
> above the cliff, the burnt area or the crossing by more than the difference between seeds, and by at least 15 minutes, 25 % of the area (and 20 ha) or half of the runs, in 11 of 12 groups with embers on. The burnt area
> after 2 hours was 1.1 to 14 times as large. Which treatment is nearer to real fires is not known: it needs an expert.
>
> *Measurement:* `studies/cliff-effect/RESULTS.md` (rule written before the runs in `METHOD.md`).

## Limits

- **The starts were chosen where a wall should matter most:** close below the most continuous walls, with the wind made to fit. A fire far from cliffs, or on a plateau, will differ less or not at all. The study does not
  say how often a FireSim user meets such a place.
- **One weather.** A hot day with a strong wind. Nothing is known here about a mild day or a night.
- **Steep ground in B and C is outside the validated range.** The slope rule is capped from 40 degrees, and FireSim marks heads on slopes over 20 degrees as not validated. The speed with which the
  fire climbs in B and C is therefore uncertain. The gap to A may be too large for that reason.
- **30 m cells, 6 km.** A gully narrower than a cell cannot be seen. At other cell sizes the wall has other gaps. The canopy data that decides rule C is not validated on cliffs, and a third of the cells it opens at Katoomba and Grose are very steep (S6).
- **The edge of the area** is touched in 485 of the 576 runs, from minute 38 on, and mostly earlier in B and C. From then on the area is cut off, so the difference at 2 hours is, if anything, too small.
- **"Not within 2 hours"** counts as 2 hours, so the minutes are at least that much.
- **Not run:** other sites, the fast air (only in the pilot, at one start, where it gave the same picture), 20 m cells, rules between A and C, H-sim itself. No run planned after the pilot was left out.
- The code was `develop` at commit `aeb6d4b`. The 0.10.0 correction of the Head fire figure is not in it. This study does not use that figure.

**Cost:** 73 minutes with 6 processes in a container (Node 24), after a pilot of 6 minutes.
