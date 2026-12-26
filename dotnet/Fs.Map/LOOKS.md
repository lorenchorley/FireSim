# The chosen looks on the 3-D map

The twelve looks that the owner chose are in [`GRAPHICS.md`](../../docs/plans/dotnet/GRAPHICS.md). This page says how they are built into the map, how to add one, and what in each of them is only decoration.

State: **G4 [flames with volume]** and **G9 [smoke with volume]** can be drawn, and **G16 [burnt ground]** and **J12 [what the fire left]** (lane "ground and light"). The others have a switch that is marked as not built.

## The seam

`src/render` is frozen and has no place to plug a look in. It has one call that every frame goes through: `renderer.render(scene, camera)`. `bridge/looks/lookHost.ts` stands around that call. Nothing in `src/` was changed, and no build alias was needed.

- **No look on:** the call goes through untouched. The map is today's, pixel for pixel. The host is not even made until the first look is switched on.
- **A look on:** the frame has four steps.
  1. The same scene is drawn into a picture with its depth. What a look stands in for (today's flames, for example) is left out.
  2. A look that needs its own smaller picture draws it (`march`).
  3. One pass puts everything on the screen, from the pieces of the looks (`compose`): `bend`, `surface`, `over`, `finish`.
  4. Embers, arrows, names and icons are drawn over it.
- **A look that is not ready yet:** today's look stays until the browser has prepared the new one. The first picture never waits.

The private parts of the view that this needs are listed in one place, `bridge/air/sceneInside.ts`, which stops at once with a clear message when one is missing. The smallest hook that `src/render` could offer instead is a list of functions called in `SceneView.frame` in place of the one `renderer.render` call.

### What a look can use

| Need | Where |
|---|---|
| Leave out something of today | `replaces`: `flames`, `smoke`, `embers`, `sky`, `trees`, `ground`. The coloured layers and their keys are painted on today's ground: leave `ground` out only while none of them is shown (rule 3) |
| Flames, smoke, ground height, noise in a shader | `needs` names `flames` or `smoke`; the blocks of `fieldsGlsl.ts` read them. They are filled from the snapshot by `fields.ts`, once for all looks, also when G4 and G9 are off. Before the first drawing with noise, ask `fields.noiseReady()` in `prepare` |
| Another sun or sky light, more or less haze, how thick smoke is at the eye | `light` writes `uSunLight`, `uSkyLight`, `uLightExposure`, `uFogColour`, `uFogDensity`, `uSmokeNear`. Smoke and all looks follow, today's materials do not |
| Move what is seen (hot air) | `bend` |
| Light or shade on ground and trees | `surface` |
| Something in front of the picture | `over` |
| The camera: exposure, glare, blur, heat camera | `develop` makes its own small pictures from the joined picture, which is linear and keeps what is brighter than the screen. `finish` then brings the result to 0 to 1 |

Embers, arrows, names and icons are drawn after the camera: glare and blur do not reach them.

A look writes nothing back to the snapshot.

## The switches

| Where | What |
|---|---|
| `bridge/looks/looks.ts`, `MapLooks.cs` | The list. A test compares the two |
| `SceneView.SetLooks(ids)` | Switches these on and all others off, at any time |
| `MapOptions.Looks` | What the map starts with. The simulation screen gives it the preference `firesim.looks`, a list such as `["g4","g9"]` |
| `MapLooks.With(ids, id, on)` | The new list after one press, for the place in *Settings* |
| `SceneView.LookStats()` | What is drawn now, pictures per second, time on the graphics card, level of detail |
| `SceneView.MeasureLooks()` | The cost of each look alone and of all together |

All looks are off until the person switches one on. *Settings* has no row for them yet: it needs one box for each entry of `MapLooks.All` with `Built`, `Prefs.SetPref(MapLooks.PreferenceKey, ...)`, and `SetLooks` when a map is open.

## Speed

- The smaller picture has half the side of the map (at most 640,000 pixels). When the map stays below 30 pictures per second for one second, the detail goes one level down: a smaller picture and fewer steps. There are four levels (`stepDown.ts`), and for one second after a change nothing is judged. When the last one is still too slow, `LookStats().TooSlow` says so.
- Today's map draws a running fire at 30 pictures per second at most, so the limit in the code is 28.
- Noise is read from a small 3-D picture made once, a few milliseconds at a time. It is made between the frames, so a slow map does not wait longer for it. No shader computes noise.
- No shader reads a texture with an automatic level inside a loop. On Windows that makes the preparation long.

**Not measured on a real graphics card yet.** What is known comes from a browser that draws in software (recorded run *katoomba3-standard*, 640 x 360, detail 0, smaller picture 320 x 180). It says nothing about pictures per second on a real computer, only about the parts:

| View | Today's scene (ms) | Flames and smoke (ms) | Joining (ms) | Ready after (ms) |
|---|---|---|---|---|
| Near, minute 24, with trees | 638 | 395 | 60 | 568 |
| In the flames, minute 8, no trees | 413 | 366 | 46 | 644 |
| Wide, minute 8 | 1166 | 104 | 29 | 757 |
| Middle, minute 24 | 451 | 289 | 21 | 467 |

A new snapshot costs 40 to 70 ms on the processor, once. The time that Windows needs to prepare the shaders is not measured.

## What is simulated and what is decoration

**G4, flames with volume**

| From the simulation | Decoration |
|---|---|
| Where flames stand: only in cells that the fire has reached, as long as today's flames | The shape and the movement of the tongues |
| Flame height, spread rate, time of arrival, intensity (it makes the flame a little hotter) | Colour from an assumed temperature: 900 K at the tips to 1500 K at the foot |
| Lean: today's rule, from the wind | How deep the high part of the front is: about as deep as it is tall. Behind it flames are low and in patches |
| | Far away, flames are drawn larger than they are, by today's rule, so that the front stays visible |

**G9, smoke with volume**

| From the simulation | Decoration |
|---|---|
| Where smoke is and how much, from the air of the standard and high detail | Billows inside a cell of the air (100 m or more). They only take smoke away, never add any |
| Its height over the ground, and the shade on the ground from the real sun | The drift of the billows with the mean wind |
| | Dark where the air is hot, pale where it has cooled |
| | Smoke nearer than 700 m to the eye is drawn thinner, down to a small part of it at the eye. Drawn as it is, a person inside it would not see the fire |

How thick the smoke looks comes from the model's own smoke, with a physical estimate written in `volume/smokeField.ts` (`LOSS_PER_UNIT`). The fast detail has no smoke in its air. There the same estimated column as today is drawn, and `LookStats().Volume` says `estimated`.

**G16, burnt ground**

| From the simulation | Decoration |
|---|---|
| Where the ground is burnt, and since when: only where the fire has arrived | The pattern of char, pale ash, cracks and embers; fallen logs and branches, painted on the ground |
| Which cells still burn (`burnState`): they glow most | Glow after that: it dies down over about 25 minutes (the rule of today's ground) |
| How much pale ash: the fuel that is gone, from intensity and spread rate (Byram) | The size and place of the patches |
| Thin smoke only over burnt cells that lost fuel, leaning with the simulated wind | Which places have a thread of smoke, its height and its curls; it dies down over about 90 minutes |

Four states can be told apart: *not burnt* (the photo), *burning* (bright beds behind the front), *glowing* (black with red spots), *burnt* (black and grey).

**J12, what the fire left**

| From the simulation | Decoration |
|---|---|
| Black, without crowns, where the simulated flame was as tall as the trees | Which single crown is brown, green or gone, inside a cell |
| Brown crowns where the heat reached them: scorch height from the simulated intensity | The lower edge of a crown at half the height of the tree |
| Green crowns where the heat stayed below them, and everywhere the fire never came | The tones of brown |
| Height and cover of the trees, from the fuel map | |

Scorch height is 0.148 x intensity^(2/3) (m, kW/m). The 2/3 power and the measured range (2 to 17 m for 16 to 300 kcal/s-m) are in the summary of Van Wagner, *Height of crown scorch in forest fires*, 1973; the factor fits both ends of that range (a test checks it). It is for still air of about 25 degrees: the snapshot does not keep the weather at the moment of arrival. The spread model's phase is not used for this. It says "crown fire" for almost all burnt forest, also at 140 kW/m.

With J12 on, today's trees get the same state (bare, brown, half brown) in place of the phase, so near and far agree. The lane "land" should read it from `ground/burnField.ts` too.

With a coloured layer or the plain ground on, the burnt ground is today's and no thread of smoke is drawn: the colours of the layers must read as in their keys (rule 3). The trees keep the crown state of J12.

**How it is drawn.** `src/render` has one shader for the ground, with the coloured layers in it. `ground/groundGlsl.ts` puts the burnt ground into the text of that shader, before the layers, and the mesh gets this material while a look is on. A test and the first use check that the places in the text are still there. When one is missing, the map keeps today's ground and the browser's console says why. A look that also changes the ground (G17) must put its text into the same material: only one can be on the mesh.

**Cost.** Both are cheap, for *Small extras*: no picture of their own, a few reads of noise in the pixels that show burnt ground, and thin ribbons.

## How to add a look

1. Write `bridge/looks/<id>/<name>Look.ts`: a class with the interface `Look` of `lookTypes.ts`.
2. Give it a `compose` piece, a `march` (its own smaller picture), or objects of its own in the scene. An object with `renderOrder` 9 or more lies over the smoke. Start every name in your shader text with the look's id.
3. Add it with `this.add(...)` in the constructor of `lookHost.ts`, and set `built` in `looks.ts` and `MapLooks.cs`. These three lines are the only shared ones.
4. Tests: the snapshot has the same bytes before and after (rule 1, `fingerprint` in `testRun.ts`), and nothing is shown that the simulation does not have (rule 2).
5. Write its two columns above, look at pictures, and measure.

## Looking and measuring

```
node build-looks-page.mjs RUN_FOLDER OUT.html [TIMES]      one file with a recorded run, opens in any browser
node looks-page/shoot.mjs OUT.html FOLDER NAME=HASH ...    pictures in the container
node bridge/looks/ground/page.mjs RUN_FOLDER OUT.html [TIMES]       the same page with two more views: on the burnt ground, from above
node bridge/looks/ground/shoot.mjs OUT.html FOLDER NAME=HASH ...   its pictures, many on one loaded page
```

The page has a switch for each look, three views, the recorded times, and *Measure*. It writes the figures on the page. `OUT.html#size=1280x720&measure=1` measures at once, with that many pixels.

## Who can do what side by side

The lanes and their looks are in [`GRAPHICS.md`](../../docs/plans/dotnet/GRAPHICS.md), *Lanes of the desktop looks*. Each lane owns its folder under `bridge/looks/` and its tests. The shared lines are the three of step 3 above.

`lookHost.ts`, `lookTypes.ts`, `composePass.ts`, `fields.ts` and `fieldsGlsl.ts` belong to the lane of fire and smoke. If a place is missing there, ask for it instead of adding a second one.
