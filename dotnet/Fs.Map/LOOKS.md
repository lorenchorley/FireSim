# The chosen looks on the 3-D map

The twelve looks that the owner chose are in [`GRAPHICS.md`](../../docs/plans/dotnet/GRAPHICS.md). This page says how they are built into the map, how to add one, and what in each of them is only decoration.

State: **G4 [flames with volume]**, **G9 [smoke with volume]**, **G12 [glowing embers]**, **H11 [embers that fly far]** and **J9 [small fires join]** can be drawn. The others have a switch that is marked as not built.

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

**G12, glowing embers**

| From the simulation | Decoration |
|---|---|
| One drawn ember for each simulated ember in the air: its place and its temperature | Its size on the screen: at least about 2 points wide, so that it stays visible from far away |
| The way it moves: the simulated wind where it is, less today's fall through the air | Each one flies 2 to 4 seconds through its simulated place, then starts again, as in today's picture. The snapshot does not say which ember is which |
| Colour: its temperature, yellow white while it flames, orange to dark red while it glows | A little cooling during the drawn flight, small turns, the tail, and its shape: a flake near the eye, a point from afar. Few are large and bright, many small, because the snapshot does not say of which kind each ember is |
| Thick simulated smoke hides it, when G9 is on | The speed: 12 times the simulated one far away, down to 1.5 times near the eye. Today's is 16 times everywhere |

**H11, embers that fly far**

| From the simulation | Decoration |
|---|---|
| Only embers that lit a fire: where each came from, where it landed, how high and how long it flew | The flight is shown again and again during the first 10 minutes of the new fire |
| The landing place, and when the fire began there | The way between the two ends: straight on the map, a smooth curve in height, over any ridge |
| | The place glows as 2.5 m, larger from far away |

A snapshot names the embers that lit a fire only afterwards. Which ember in the air will light the next one is not known, and the picture does not pretend to know: every ember of G12 can.

**J9, small fires join**

| From the simulation | Decoration |
|---|---|
| Middle, size and burning state of each small fire: the burnt cells that hang together with the place where it began | Its warm light on the ground and the trees around it, stronger at night, with a slow breath |
| The moment when it joins an older fire, or has more than 80 cells: then its own light ends | Two small fires do not lean towards each other. The flames belong to G4 |

**Cost of the embers.** G12, H11 and J9 are cheap by their making: three drawings of small rectangles, no picture of their own, and work on the processor only when a snapshot arrives. They belong together under *Small extras*. Not measured on a graphics card yet; the limit for all embers together is 3 ms at 1280 x 720 on the owner's computer. Their time is not in `SceneMs`, `MarchMs` or `ComposeMs` (they are drawn after the camera): only the time of the whole frame, `MeasureLooks()`, has it.

**Real or decoration, for a trainee.** Every ember that G12 and H11 draw is a simulated one and can start a fire, or has done so. The fine embers of G13, J8 and J10, when they are built, are smaller and never land.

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

`node looks-page/ember-views.mjs OUT.html` adds two views to a finished page: *Where an ember lit a fire* and *In the embers*.

The page has a switch for each look, three views, the recorded times, and *Measure*. It writes the figures on the page. `OUT.html#size=1280x720&measure=1` measures at once, with that many pixels.

## Who can do what side by side

The lanes and their looks are in [`GRAPHICS.md`](../../docs/plans/dotnet/GRAPHICS.md), *Lanes of the desktop looks*. Each lane owns its folder under `bridge/looks/` and its tests. The shared lines are the three of step 3 above.

`lookHost.ts`, `lookTypes.ts`, `composePass.ts`, `fields.ts` and `fieldsGlsl.ts` belong to the lane of fire and smoke. If a place is missing there, ask for it instead of adding a second one.
