# The chosen looks on the 3-D map

The twelve looks that the owner chose are in [`GRAPHICS.md`](../../docs/plans/dotnet/GRAPHICS.md). This page says how they are built into the map, how to add one, and what in each of them is only decoration.

State: **G4 [flames with volume]** and **G9 [smoke with volume]** can be drawn. The ten others have a switch that is marked as not built.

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

- The smaller picture has half the side of the map (at most 640,000 pixels). When the map stays below 30 pictures per second for one second, and the graphics card is the reason, the detail goes one level down: a smaller picture and fewer, longer steps. There are four levels (`stepDown.ts`). When the last one is still too slow, `LookStats().TooSlow` says so.
- The first four seconds after opening, and one second after each change, are not judged. After 15 seconds with room the finer level is tried again. Each time that it proves too slow, the wait doubles.
- From far away (500 to 1500 m from the flames) the smaller picture and the number of smoke steps shrink further.
- Today's map draws a running fire at 30 pictures per second at most, so the limit in the code is 28.
- Noise is read from a small 3-D picture made once, a few milliseconds at a time. It is made between the frames, so a slow map does not wait longer for it. No shader computes noise.
- No shader reads a texture with an automatic level inside a loop. On Windows that makes the preparation long.

Measured on the owner's computer (Intel Arc 140T, Windows, D3D11) at commit de9df009, picture 823 x 942, minute 30, detail 0, while other work kept 12 processors busy. Median time of a frame / 95 % of the frames (ms), then the time on the graphics card:

| View | Today | G4 | G9 | Both |
|---|---|---|---|---|
| Near | 11 / 14 | 17 / 22, card 12.7 | 15 / 18, card 7.8 | 11 / 28, card 6.7 |
| Above the front | 6 / 9 | 12 / 21, card 6.4 | 12 / 17, card 7.2 | 16 / 19, card 11.7 |
| Wide | 10 / 21 | 20 / 44, card 11.9 | 20 / 27, card 11.0 | 27 / 47, card 14.2 |

Ready 360 ms after the first opening. In use: 29 to 30 pictures per second at detail 1. **H1, H4 and H6 came after this measurement.**

## What is simulated and what is decoration

**G4, flames with volume**

| From the simulation | Decoration |
|---|---|
| Where flames stand: only in cells that the fire has reached, as long as today's flames | The shape and the movement of the tongues |
| Flame height, spread rate, time of arrival, intensity (it makes the flame a little hotter) | Colour from an assumed temperature: 900 K at the tips to 1500 K at the foot |
| **H1, crown fire:** where there are trees and the simulated flame is as high as they are, or half as high in the crown phase of the model. The height is the simulated one and is not raised | How closed the wall is there, how deep, and how uneven its tips |
| Lean: today's rule, from the wind | How deep the high part of the front is: about as deep as it is tall. Behind it flames are low and in patches |
| | Far away, flames are drawn larger than they are, by today's rule, so that the front stays visible |

**G9, smoke with volume**

| From the simulation | Decoration |
|---|---|
| Where smoke is and how much, from the air of the standard and high detail | Billows inside a cell of the air (100 m or more). They only take smoke away, never add any |
| Its height over the ground, and the shade on the ground from the real sun | The drift of the billows with the mean wind |
| **H6, smoke that shows the fuel:** black over the hottest flames, grey from grass, white from damp fuel. The simulated intensity, fuel type and fuel moisture of the places that burn now say which; the way back along the simulated wind says whose smoke it is | The simulation moves one kind of smoke only: its colour is worked out here. How black, grey and white it is, and that it pales as it cools |
| **H4, flames behind dark smoke:** dark smoke holds back blue and green more than red, so fire behind it is deep red. Only where the model has smoke | Near the flames the smoke of a cell is gathered into billows with gaps, three times as thick. Their movement, and the red light in them |
| | Smoke nearer than 700 m to the eye is drawn thinner, down to a small part of it at the eye. Drawn as it is, a person inside it would not see the fire |

How thick the smoke looks comes from the model's own smoke, with a physical estimate written in `volume/smokeField.ts` (`LOSS_PER_UNIT`). The fast detail has no smoke in its air. There the same estimated column as today is drawn, and `LookStats().Volume` says `estimated`.

H1, H4 and H6 have no switch of their own: they are the right use of simulated values in the same walk, and part of G4 and G9.

Not drawn on purpose: trees ahead of the front that catch fire like torches, as in the sketch of H1. The simulation does not say that they burn.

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
```

The page has a switch for each look, three views, the recorded times, the number of pixels, the detail, night, and *Measure*. It writes the figures on the page. `OUT.html#size=1280x720&measure=1` measures at once, with that many pixels.

## Who can do what side by side

The lanes and their looks are in [`GRAPHICS.md`](../../docs/plans/dotnet/GRAPHICS.md), *Lanes of the desktop looks*. Each lane owns its folder under `bridge/looks/` and its tests. The shared lines are the three of step 3 above.

`lookHost.ts`, `lookTypes.ts`, `composePass.ts`, `fields.ts` and `fieldsGlsl.ts` belong to the lane of fire and smoke. If a place is missing there, ask for it instead of adding a second one.
