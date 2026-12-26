# Words and figures that the C# application changed

[`claims.md`](claims.md) and [`safety-wording-review.md`](safety-wording-review.md) are made from the TypeScript, which is frozen. They still show the old words. This page lists what the C# application says now, and why.
Decisions: D45 and D46 in [`DECISIONS.md`](../plans/DECISIONS.md), section 8 of the [contract](../plans/dotnet/CONTRACT.md).

## How a fire can be attacked

One table is the source: `IntensityTable.NswRfs2014` in [`SafetyWords.cs`](../../dotnet/Fs.App/SafetyWords.cs). The colours and their limits did not change: they already fell on the limits of the new table.

| Intensity (kW/m) | Before | Now | Source of the new words |
|---|---|---|---|
| under 500 | Hand tools can hold it | Attack usually possible | NSW RFS 2014, row 50 to 500 |
| 500 to 2,000 | Tankers and machinery | Too intense for direct attack | NSW RFS 2014, row 500 to 2,000 |
| 2,000 to 4,000 | Limit of direct attack | Indirect attack recommended | NSW RFS 2014, row 2,000 and more |
| 4,000 to 10,000 | Indirect attack only | Indirect attack recommended | the same row |
| 10,000 to 30,000 | Crown fire likely | the same | CFA readiness levels |
| over 30,000 | Uncontrollable | the same | **None.** It is our own word. The CFA level speaks of a blow-up |

**Source.** Matthews and others (2019), *Australian Fire Danger Rating System: Research Prototype*, NSW RFS: tables 2.5 (NSW RFS, 2014) and 2.9 (CFA). Our notes: [`10-firefighter-education.md`](../research/10-firefighter-education.md), 4.4.
The original table of 2014 was not read, only this copy. It is for forest with 20 t/ha of fuel. The key names the forest and the year.

**Places that read the table:** the key in Layers and on the map, *Max intensity* in Stats, *Intensity* in the glossary, the *Fire intensity* row in Layers and in the model card. The map itself still sends the old words, and the application replaces them.
The insight cards and the desktop link hold no copy. The crown fire card already agreed with the table.

*Max intensity* said "crown fire likely" above 30,000 kW/m too. It now has the word of the key.

## The Head fire figure after the fire has stopped

Finding F3, claim `C-HEAD-TILE`. **Closed in C#.**

- **Cause.** The figure was the speed with which the edge had *arrived*. A burnt cell beside unburnt fuel counted as edge for ever, also when nothing burnt there and the next cell could not burn.
- **Now.** While any cell burns, the figure is as before. Once none burns, an edge has the speed with which the fire can enter the next cell now, and never more than the speed with which it came. If it can enter none, the tile shows "–" and "no active head".
- **Why only once nothing burns?** A first version also judged the burnt-out parts of a fire that still moved. In three runs of two hours it changed 179 of 354 pictures, always to a lower speed, and in 96 of these the old figure was nearer to the fastest spread of the next two minutes. Too low a speed is the unsafe error.
- **What remains.** While the last cells burn out, the figure can still be that of an edge that has already stopped.
- **Why not zero as soon as nothing burns?** A slow fire can be between two cells. "No active head" on a fire that still creeps would be the unsafe error.
- **Comparison.** `SimulationOptions.HeadFire = AsInTypeScript` gives the old figure.
- **Check.** `HeadFireStopTests`: the 560 random stress cases of 0.10.0 were run on the C# engine on 2026-12-26. With the old rule the speed stays in 13 cases, the same number as in the TypeScript. With the new rule it stays in none. In none does a picture say "no active head" and the fire then grow in the next minute, apart from a new ignition or a spot fire.
- **The insight cards.** They work out their own head fire and had the same leftover. They now follow the same rule, once nothing burns. When the fire has stopped, *Night slowdown* gives no card, and *Embers landing far ahead* leaves out the estimate of the operational model, which needs a speed. It does not say "0 km".
- **The card on stringybark.** It says that bark "is shedding burning strips". It looked at the whole edge, also where nothing burns any more. Now it is not given while no cell burns. The rule of the TypeScript still gives it.

## Cliffs

The study behind it: [`cliff-effect`](../../studies/cliff-effect/SPEC-FOR-CSHARP.md), section 8.

| Where | Before | Now | Why |
|---|---|---|---|
| Key of the landforms | "cliffs and flat ground slow a fire down" | A cliff stops fire on the ground in this app, but a real fire can get past one | In the model a cliff is a wall. Flat ground does not slow a fire: it only gives it no push |
| Warning on coarse terrain | Steeper cliffs may make the fire faster | Gullies may; a real cliff may be missing, and in this app a cliff stops fire on the ground | In the model a steeper cliff is a wall |
| Help, *Cliffs and rock* | Only how cliffs are drawn | Also: a cliff is a wall for fire on the ground, real fires get past, and unburnt ground above is no sign of safety | Condition 4 of D46 |

The help holds for today's rule. When walls with trees open (D46), it needs one more sentence.

## The card "How sure are we?"

Its data are in [`validity-card.json`](../../dotnet/Fs.App/validity-card.json). `ValidityFiguresTests` works out the figures below again from the files of the studies, and the ones on grass with the C# formula.

| Sentence | Change | Why |
|---|---|---|
| The checks | They "were run with the earlier version". In 8 recorded runs both versions gave exactly the same fire | The properties, fixed scenarios, stress cases, browser check, grid study and setting study were never run with the C# engine. `WholeRunTests` compares the 8 runs |
| Known faults | Now right after the first warning, not at the end | A reader who stops early must see them |
| *Head fire* fault | Removed | Closed, see above |
| Fixed scenarios | "recorded", not "unchanged" | It was the first recording. There was nothing to compare with |
| Fast, Standard and High | One sentence: 12 runs, 1 % to 101 % | The old paragraph was too hard to read |
| Grass fires | Adds: about 15 % too slow against the full speed that the researchers worked out | It was measured and not said |
| Validation scenarios | Two known gaps, not three | The third, "one long forecast-based scenario", is the strict form of the second (V21) |
| Speed | "This version has not been timed on them, and it has not been timed on a phone" | The one phone that was timed ran the old version |
| Instructors | "No instructor has reviewed any safety advice in this app: cards, Help or map keys" | It named the cards only |
| Time | "Do not use this app to judge how much time you have" | "it" could mean the fire |

The register counts 65 claims, as at the run of the checks. In C#, `C-HEAD-TILE` is closed and `C-INTENSITY-BANDS` has a test against our notes. The counts change when the register is made again for C#.

## Not decided here

Every question of the instructor's sheet stays open and its words stay as they were, except numbers 22 and 23 (the intensity key), which D45 answers. The sheet still shows the old words for these two.
