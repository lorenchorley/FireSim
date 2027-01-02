# The cliff rule in C# (D46)

For the "words" lane, which owns the screens, and for the person who joins the rule to the scenario builder.

Rule and reasons: [`SPEC-FOR-CSHARP.md`](../../studies/cliff-effect/SPEC-FOR-CSHARP.md) and [`EVIDENCE.md`](../../studies/cliff-effect/EVIDENCE.md). Code: `Fs.Solver/Fire/CliffRule.cs`. Tests: `Fs.Solver.Tests/Cliffs`.

A wall cell becomes ordinary ground when trees are known to cover 70 % or more of it, its slope is at most 60 degrees, and less than 30 % of it is steeper than 60 degrees. The rule never makes a new wall. Without a tree map, nothing opens.

## The four conditions of the contract, section 8

**1. The counts.** Three sites, 6 km, 30 m cells. They are the counts of the study, also those of the opened cells that have no fuel.

| Site | Walls today | Opened | Walls left | New walls | Opened, but no fuel |
|---|---|---|---|---|---|
| Katoomba | 1,811 | 433 | 1,378 | 0 | 2 |
| Kanangra | 2,951 | 1,112 | 1,839 | 0 | 1 |
| Grose | 1,791 | 359 | 1,432 | 0 | 4 |

**2. The claim.** See below.

**3. The limits, each moved once.** Opened cells:

| Limits | Katoomba | Kanangra | Grose |
|---|---|---|---|
| As specified: 0.7, 60 degrees, 0.3 | 433 | 1,112 | 359 |
| Trees on 60 % | 454 (+5 %) | 1,164 (+5 %) | 377 (+5 %) |
| Trees on 80 % | 398 (-8 %) | 1,027 (-8 %) | 340 (-5 %) |
| Slope up to 55 degrees | 372 (-14 %) | 1,053 (-5 %) | 286 (-20 %) |
| Slope up to 65 degrees | 450 (+4 %) | 1,113 (0 %) | 398 (+11 %) |
| Less than 20 % steeper than 60 degrees | 343 (-21 %) | 980 (-12 %) | 302 (-16 %) |
| Less than 40 % steeper than 60 degrees | 525 (+21 %) | 1,239 (+11 %) | 419 (+17 %) |

The result depends most on the share that is steeper than 60 degrees (up to 21 %), and little on the tree cover. No choice opens more than 42 % of the walls of a site. This counts cells. How the limits change the fires was not measured.

**4. The words.** See below. They are not on the screens yet.

## The claim

To add to the list of claims when the rule is on. It replaces the draft C-CLIFF-WALL at the end of [`RESULTS.md`](../../studies/cliff-effect/RESULTS.md).

> **C-CLIFF-WALL** (area: Fire spread; status: **known gap**)
>
> *Claim:* Fire on the ground cannot cross a cliff in this app; only embers do. A 30 m cell is a cliff when it is steeper than 45 degrees, or has enough ground steeper than 60 degrees inside it. A cell that trees are known to cover for 70 % or more is not a cliff when it is at most 60 degrees steep and less than 30 % of it is steeper than 60 degrees.
>
> *Source:* `CliffRule.cs`; an assumption of FireSim. The limits were chosen before any fire was looked at. They are not fitted.
>
> *Compared with:* outlines of past fires, which show burnt ground on such slopes. An outline does not show how the fire came there.
>
> *Not known:* whether fire on the ground climbs these slopes, and how fast. The outlines suggest that it is slower there than the app makes it. The slope rule of the app was not measured on slopes over about 20 degrees.
>
> *Known error:* Broken cliffs and bare rock stay walls, although real fires get past them by ledges and gullies. The number of opened cells changes by up to 21 % when one limit is moved.

## Words to change

For the "words" lane. The first two are wrong today, with or without the rule.

| Where | Now | Proposed |
|---|---|---|
| `Fs.App/Legends.cs`, `landform` (from `src/ui/legends.ts:303`; the same in `src/render/legends.ts:599`) | "... and cliffs and flat ground slow a fire down." | "... flat ground slows a fire down, and a cliff stops a fire on the ground: in this app only embers cross it." |
| `Fs.App/Screens/Sim/DataCard.razor`, coarse terrain (from `src/ui/screens/sim/sheet.ts:459`) | "Coarse terrain: real gully walls and cliffs are likely steeper than shown, so fire may be faster on them." | "Coarse terrain: real gully walls are likely steeper than shown, so a real fire may be faster on them. Real cliffs may be missing, so the fire here may cross ground that would stop it." |
| `Fs.App/Screens/Sim/HelpContent.cs`, *Cliffs and rock* | How cliffs are drawn. Nothing on fire | Add: "A cliff, or very steep ground, is a wall in this app: fire on the ground cannot cross it, only embers do. Steep slopes that trees are known to cover are not walls. Real fires also get past cliffs by ledges and gullies that this app does not see. Ground that stays unburnt above a cliff is not a sign of safety." |

The sentence "Steep slopes that trees are known to cover are not walls" is true only when the rule is on. Leave it out until then.

## The fires with the cliffs opened

The fires of the cliff study, in C#, built with `OpenWoodedWalls` off and on: three sites, two starts each just below a cliff, wind up to the cliff or along it, 2 hours, standard detail, embers on, 3 seeds. The starts were chosen where a cliff should matter most. Study: `CliffFireStudy`. The last two columns are the TypeScript study with the same rule (3 to 8 seeds).

Burnt area after 2 hours in hectares, mean (smallest to largest). For the opened runs, ground that was a cliff is left out, so that opening it does not add area by itself.

| Site, start, wind | Cliffs closed | Opened | Times | Reaches 300 m past the top, closed / opened | TypeScript, closed | TypeScript, opened |
|---|---|---|---|---|---|---|
| Katoomba 1, up | 387 (337 to 415) | 219 (58 to 373) | 0.57 | 2 / 0 of 3 | 396 (59 to 625) | 269 (72 to 535) |
| Katoomba 1, along | 147 (136 to 166) | 190 (184 to 199) | 1.30 | 0 / 0 | 158 | 190 |
| Katoomba 2, up | 449 (214 to 572) | 1,012 (913 to 1,146) | **2.25** | **0 / 3** (18 to 20 min) | 567 (107 to 783) | 1,011 (902 to 1,148) |
| Katoomba 2, along | 579 (575 to 586) | 634 (600 to 666) | 1.10 | 0 / 0 | 577 | 626 |
| Kanangra 1, up | 281 (270 to 291) | 328 (295 to 390) | 1.17 | 0 / 1 | 279 | 317 |
| Kanangra 1, along | 744 (724 to 756) | 763 (736 to 777) | 1.03 | 0 / 0 | 743 | 758 |
| Kanangra 2, up | 1,226 (1,184 to 1,279) | 1,255 (1,230 to 1,268) | 1.02 | 3 / 3 | 1,230 | 1,262 |
| Kanangra 2, along | 499 (495 to 502) | 690 (668 to 710) | **1.38** | **0 / 3** (about 2 h) | 512 | 742 |
| Grose 1, up | 33 | 32 | 0.98 | 0 / 0 | 33 | 33 |
| Grose 1, along | 73 | 76 | 1.04 | 0 / 0 | 74 | 77 |
| Grose 2, up | 56 | 62 (55 to 78) | 1.11 | 0 / 0 | 147 (57 to 778) | 191 (55 to 737) |
| Grose 2, along | 364 | 365 | 1.00 | 0 / 0 | 370 | 368 |

- In most places little changes. In two of the twelve cases the fire gets over the cliff on the ground, and burns 1.4 to 2.3 times the area.
- Katoomba 1 with the wind up the cliff burns less in these runs. In three of the four sets of runs there (both programs, closed and opened) the largest fire is 6 to 11 times the smallest, by the chance of the embers, so three seeds do not show a real difference.
- This compares two rules of the same model. It does not say which is nearer to a real fire.

## Joining it to the scenario builder

Done in `Fs.Scenario/Build.cs`, after the canopy step and before the vegetation step. `ScenarioRequest.OpenWoodedWalls` turns it on. It is false by default, and then the scenario is that of the TypeScript.

- **Still to do, by the application:** nothing sets the field yet. Switch it on when the words above are on the screens. `Fs.App/Contracts/ScenarioRequest.cs` is a separate record and has no such field.
- The rule runs once, at the build. Never during a run: the walls would change under the fire.
